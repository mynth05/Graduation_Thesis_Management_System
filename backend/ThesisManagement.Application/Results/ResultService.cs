using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using ThesisManagement.Domain.ValueObjects;

namespace ThesisManagement.Application.Results;

// Trọng số đọc từ tệp cấu hình (Grading:Weights).
public sealed class WeightOptions
{
    public decimal Supervisor { get; set; }
    public decimal Reviewer { get; set; }
    public decimal Defense { get; set; }
}

public sealed record PendingScoreDto(ScoreType Type, Guid ExaminerId, string ExaminerName);
public sealed record RecordedScoreDto(ScoreType Type, Guid ExaminerId, string ExaminerName, decimal Value);
public sealed record ResultRowDto(Guid ThesisId, string StudentCode, string StudentName, Guid? CommitteeId,
    decimal? Supervisor, decimal? Reviewer, decimal? Defense, decimal? Total,
    bool Published, DateTimeOffset? PublishedAt, IReadOnlyList<PendingScoreDto> Missing,
    IReadOnlyList<RecordedScoreDto> Scores);
public sealed record PublishInput(Guid? CommitteeId);
public sealed record CorrectionInput(ScoreType Type, Guid ExaminerId, decimal Value, string Reason);
public sealed record ReopenInput(DateTimeOffset Until, string Reason);
public sealed record MyResultDto(Guid ThesisId, string RoundName, decimal Supervisor, decimal Reviewer,
    decimal Defense, decimal Total, DateTimeOffset PublishedAt);

public sealed record ResultItem(Thesis Thesis, Result Result);

public enum ResultAction { Published, Corrected }

// Bước 5, P2: nhật ký công bố và hiệu chỉnh.
public sealed record ResultEvent(Guid ThesisId, Guid AdminId, ResultAction Action, decimal? PreviousTotal,
    decimal Total, DateTimeOffset At);

public interface IResultJournal
{
    void AddNotification(Notification notification);
    void AddEntry(ResultEvent change);
    void AddEntry(RoundChange change);
}

public interface IResultRepository
{
    // Đồ án đã xếp hội đồng hoặc đã công bố trong đợt, thuộc phạm vi quản trị, lọc theo hội đồng nếu có.
    Task<IReadOnlyList<ResultItem>> RoundAsync(Guid roundId, Guid adminId, Guid? committeeId, CancellationToken token);

    // Khóa đợt, nạp như RoundAsync, chạy thay đổi rồi lưu kết quả, thông báo và nhật ký trong một giao dịch.
    Task<T> ChangeAsync<T>(Guid roundId, Guid adminId, Guid? committeeId,
        Func<IReadOnlyList<ResultItem>, T> change, CancellationToken token);

    // Đồ án đã công bố kết quả của sinh viên.
    Task<IReadOnlyList<ResultItem>> PublishedForStudentAsync(Guid studentId, CancellationToken token);

    // Hạn nhập điểm dùng chung cả đợt nên phải quản lý sinh viên của mọi đồ án trong đợt.
    Task<bool> ManagesRoundAsync(Guid roundId, Guid adminId, CancellationToken token);
}

// UC15: quản trị tổng hợp, công bố và hiệu chỉnh kết quả; sinh viên xem điểm đã công bố.
public sealed class ResultService(IResultRepository repository, ICurrentUser current, TimeProvider clock,
    ScoreWeights weights, IDefenseScoreStrategy strategy, IResultJournal journal)
{
    private Admin Admin() => RoundAccess.ActiveUser(current) as Admin ?? throw new UnauthorizedAccessException();

    // Bước 1–4, P1: bảng điểm theo đợt hoặc hội đồng, kèm điểm còn thiếu.
    public async Task<ResultRowDto[]> BoardAsync(Guid roundId, Guid? committeeId, CancellationToken token)
    {
        var admin = Admin();
        var items = await repository.RoundAsync(roundId, admin.Id, committeeId, token);
        return items.Select(Row).OrderBy(r => r.StudentCode).ToArray();
    }

    // Bước 4–6: công bố các đồ án đủ điểm; P1: đồ án thiếu điểm không được công bố.
    public Task<ResultRowDto[]> PublishAsync(Guid roundId, Guid? committeeId, CancellationToken token)
    {
        var admin = Admin();
        return repository.ChangeAsync(roundId, admin.Id, committeeId, items =>
        {
            var now = clock.GetUtcNow();
            foreach (var item in items.Where(i => !i.Result.IsPublished && i.Result.MissingScores().Count == 0))
            {
                item.Result.Publish(admin, weights, now);
                var total = item.Result.ReadPublished(strategy).Total;
                journal.AddEntry(new ResultEvent(item.Thesis.Id, admin.Id, ResultAction.Published, null, total, now));
                journal.AddNotification(new Notification(item.Thesis.Student.Id, NotificationType.Result,
                    $"Kết quả đồ án đã được công bố, điểm tổng hợp {total}.", now));
            }
            return items.Select(Row).OrderBy(r => r.StudentCode).ToArray();
        }, token);
    }

    // P1: còn thiếu điểm khi đã hết hạn thì mở lại hạn nhập điểm, kèm lý do, nhật ký và báo người còn thiếu.
    public async Task<ResultRowDto[]> ReopenAsync(Guid roundId, ReopenInput input, CancellationToken token)
    {
        var admin = Admin();
        if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Trim().Length > 1000)
            throw new ArgumentException("Reason required, at most 1000 characters.");
        if (!await repository.ManagesRoundAsync(roundId, admin.Id, token))
            throw new UnauthorizedAccessException();
        return await repository.ChangeAsync(roundId, admin.Id, null, items =>
        {
            var now = clock.GetUtcNow();
            var pending = items.Where(i => !i.Result.IsPublished).SelectMany(i => i.Result.MissingScores()).ToArray();
            if (pending.Length == 0) throw new InvalidOperationException("No missing scores.");
            items[0].Thesis.Round.ReopenScoreEntry(input.Until, now);
            journal.AddEntry(new RoundChange(roundId, admin.Id, RoundAction.ScoreEntryReopened, now,
                $"Hạn mới {input.Until:O}. Lý do: {input.Reason.Trim()}"));
            foreach (var examinerId in pending.Select(p => p.Examiner.Id).Distinct())
                journal.AddNotification(new Notification(examinerId, NotificationType.Result,
                    $"Hạn nhập điểm được mở lại đến {input.Until.ToUniversalTime():dd/MM/yyyy HH:mm} (UTC), bạn còn điểm chưa nhập.", now));
            return items.Select(Row).OrderBy(r => r.StudentCode).ToArray();
        }, token);
    }

    // P2: sửa sau khi công bố, tính lại điểm tổng hợp và ghi nhật ký.
    public Task<ResultRowDto> CorrectAsync(Guid roundId, Guid thesisId, CorrectionInput input, CancellationToken token)
    {
        var admin = Admin();
        return repository.ChangeAsync(roundId, admin.Id, null, items =>
        {
            var item = items.SingleOrDefault(i => i.Thesis.Id == thesisId) ?? throw new KeyNotFoundException();
            var now = clock.GetUtcNow();
            var before = item.Result.ReadPublished(strategy).Total;
            item.Result.Correct(admin, input.Type, input.ExaminerId, input.Value, input.Reason, now);
            var after = item.Result.ReadPublished(strategy).Total;
            journal.AddEntry(new ResultEvent(thesisId, admin.Id, ResultAction.Corrected, before, after, now));
            journal.AddNotification(new Notification(item.Thesis.Student.Id, NotificationType.Result,
                $"Điểm đồ án đã được hiệu chỉnh, điểm tổng hợp {after}.", now));
            return Row(item);
        }, token);
    }

    // Hậu điều kiện (2): sinh viên chỉ xem được kết quả đã công bố.
    public async Task<MyResultDto[]> MineAsync(CancellationToken token)
    {
        var student = RoundAccess.ActiveUser(current) as Student ?? throw new UnauthorizedAccessException();
        var items = await repository.PublishedForStudentAsync(student.Id, token);
        return items.Where(i => i.Result.IsPublished).Select(i =>
        {
            var grades = i.Result.ReadPublished(strategy);
            return new MyResultDto(i.Thesis.Id, i.Thesis.Round.Name, grades.Supervisor, grades.Reviewer,
                grades.Defense, grades.Total, i.Result.PublishedAt!.Value);
        }).ToArray();
    }

    private ResultRowDto Row(ResultItem item)
    {
        var (thesis, result) = item;
        var missing = result.MissingScores();
        var grades = result.IsPublished ? result.ReadPublished(strategy)
            : missing.Count == 0 ? result.Preview(weights, strategy) : null;
        decimal? First(ScoreType type) => result.Scores.FirstOrDefault(s => s.Type == type)?.Value;
        return new ResultRowDto(thesis.Id, thesis.Student.StudentCode, thesis.Student.FullName, thesis.Committee?.Id,
            grades?.Supervisor ?? First(ScoreType.Supervisor), grades?.Reviewer ?? First(ScoreType.Reviewer),
            grades?.Defense ?? result.CommitteeScore(strategy), grades?.Total, result.IsPublished, result.PublishedAt,
            missing.Select(m => new PendingScoreDto(m.Type, m.Examiner.Id, m.Examiner.FullName)).ToArray(),
            result.Scores.OrderBy(s => s.Type).ThenBy(s => s.Examiner.FullName)
                .Select(s => new RecordedScoreDto(s.Type, s.Examiner.Id, s.Examiner.FullName, s.Value)).ToArray());
    }
}