using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Application.Grading;

public sealed record ScoreInput(decimal Value, string? Comment);
public sealed record OwnScoreDto(ScoreType Type, decimal? Value);
public sealed record GradingThesisDto(Guid ThesisId, string StudentCode, string StudentName, string? Title,
    IReadOnlyList<OwnScoreDto> Scores, DateTimeOffset Deadline, bool Published, Guid RoundId, string Round);
public sealed record ScoreDto(Guid ThesisId, ScoreType Type, decimal Value, string? Comment,
    int DefenseSheets, decimal? CommitteeScore);

public sealed record GradingItem(Thesis Thesis, Result? Result);

// Hậu điều kiện (3): nhật ký nhập và sửa điểm. Previous là null ở lần nhập đầu.
public sealed record ScoreEvent(Guid ThesisId, Guid ExaminerId, ScoreType Type, decimal? Previous,
    decimal Value, DateTimeOffset At);

public interface IGradingJournal
{
    void AddEntry(ScoreEvent change);
}

public interface IGradingRepository
{
    // Đồ án mà giảng viên là GVHD, GVPB hoặc thành viên hội đồng, kèm kết quả nếu đã có.
    Task<IReadOnlyList<GradingItem>> GradedByAsync(Guid lecturerId, CancellationToken token);

    // Khóa đợt như UC08, UC09, UC12, UC13; nạp đồ án và kết quả (tạo mới nếu chưa có),
    // chạy thay đổi rồi lưu điểm và nhật ký trong một giao dịch. Ném KeyNotFoundException nếu không có đồ án.
    Task<T> ChangeAsync<T>(Guid thesisId, Func<Thesis, Result, T> change, CancellationToken token);
}

// UC14: giảng viên nhập điểm theo vai trò trên đồ án.
public sealed class GradingService(IGradingRepository repository, ICurrentUser current, TimeProvider clock,
    IDefenseScoreStrategy strategy, IGradingJournal journal)
{
    private Lecturer Lecturer() =>
        RoundAccess.ActiveUser(current) as Lecturer ?? throw new UnauthorizedAccessException();

    // Bước 1: đồ án và các loại điểm giảng viên được nhập.
    public async Task<GradingThesisDto[]> ListAsync(CancellationToken token)
    {
        var lecturer = Lecturer();
        var items = await repository.GradedByAsync(lecturer.Id, token);
        return items
            .Select(item => (item, roles: GradingRole.HeldBy(item.Thesis, lecturer)))
            .Where(x => x.roles.Count > 0)
            .OrderBy(x => x.item.Thesis.Student.StudentCode)
            .Select(x => new GradingThesisDto(x.item.Thesis.Id, x.item.Thesis.Student.StudentCode,
                x.item.Thesis.Student.FullName, x.item.Thesis.OfficialReport?.Title,
                x.roles.Select(role => new OwnScoreDto(role.Type,
                    x.item.Result?.Find(role.Type, lecturer.Id)?.Value)).ToArray(),
                x.item.Thesis.Round.ScoreDeadline, x.item.Result?.IsPublished == true,
                x.item.Thesis.Round.Id, x.item.Thesis.Round.Name + " · " + x.item.Thesis.Round.AcademicYear))
            .ToArray();
    }

    // Bước 2–5: nhập lần đầu; O2: đã có điểm thì sửa và ghi điểm cũ vào nhật ký.
    public Task<ScoreDto> SaveAsync(Guid thesisId, ScoreType type, ScoreInput input, CancellationToken token)
    {
        if (!Enum.IsDefined(type)) throw new ArgumentException("Unknown score type.");
        var lecturer = Lecturer();
        return repository.ChangeAsync(thesisId, (thesis, result) =>
        {
            var role = GradingRole.For(type);
            if (!role.Holds(thesis, lecturer)) throw new KeyNotFoundException();   // tiền điều kiện (1)
            var now = clock.GetUtcNow();
            decimal? previous = null;
            if (result.Find(type, lecturer.Id) is null)
                result.Record(role.Issue(thesis, lecturer, input.Value, input.Comment), now);
            else
                previous = result.Revise(lecturer, type, input.Value, input.Comment, now);

            var score = result.Find(type, lecturer.Id)!;
            journal.AddEntry(new ScoreEvent(thesis.Id, lecturer.Id, type, previous, score.Value, now));
            return new ScoreDto(thesis.Id, type, score.Value, (score as DefenseScoreSheet)?.Comment,
                result.Scores.OfType<DefenseScoreSheet>().Count(), result.CommitteeScore(strategy));
        }, token);
    }
}