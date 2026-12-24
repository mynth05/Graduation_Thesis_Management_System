using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Application.Statistics;

// Lỗi nghiệp vụ có thông báo hiển thị được cho quản trị.
public sealed class ArchiveException(string message) : Exception(message);

public interface IStatisticsStore
{
    // Đợt kèm sinh viên, hạn mức, đồ án, bài nộp, nhận xét và kết quả.
    Task<RoundData> LoadAsync(Guid roundId, CancellationToken token);

    // Khóa đợt, nạp như LoadAsync, chạy thay đổi rồi lưu đợt, nhật ký và thông báo (nếu có) trong một giao dịch.
    Task<T> ChangeAsync<T>(Guid roundId, Func<RoundData, (T Value, RoundChange Entry, Notification? Notice)> change,
        CancellationToken token);
}

// UC20: quản trị xem, xuất thống kê và lưu trữ đợt.
public sealed class StatisticsService(IStatisticsStore store, ICurrentUser current, TimeProvider clock,
    IDefenseScoreStrategy strategy)
{
    public async Task<RoundStatisticsDto> GetAsync(Guid roundId, CancellationToken token)
    {
        RoundAccess.Admin(current);
        return RoundStatistics.Build(await store.LoadAsync(roundId, token), strategy, clock.GetUtcNow());
    }

    public async Task<byte[]> ExportAsync(Guid roundId, CancellationToken token) =>
        StatisticsCsv.Write(await GetAsync(roundId, token));

    // Bước 4: sau khi lưu trữ, hồ sơ, tin nhắn và điểm của đợt chỉ còn đọc được.
    public Task<RoundStatisticsDto> ArchiveAsync(Guid roundId, CancellationToken token)
    {
        var admin = RoundAccess.Admin(current);
        return store.ChangeAsync(roundId, data =>
        {
            var now = clock.GetUtcNow();
            var waiting = data.Round.UnsettledTheses;
            if (waiting.Count > 0)                                                     // U2
                throw new ArchiveException("Còn đồ án chưa công bố kết quả, mã sinh viên: " +
                    string.Join(", ", waiting.Select(t => t.Student.StudentCode).Order()) + ".");
            data.Round.Archive(now);
            return (RoundStatistics.Build(data, strategy, now),
                new RoundChange(roundId, admin.Id, RoundAction.Archived, now, data.Round.Name), (Notification?)null);
        }, token);
    }

    // Đồ án dừng trước khi bảo vệ: quản trị kết thúc kèm lý do, tính 0 điểm, để đợt lưu trữ được.
    public Task<RoundStatisticsDto> CloseThesisAsync(Guid roundId, Guid thesisId, string reason,
        CancellationToken token)
    {
        var admin = RoundAccess.Admin(current);
        return store.ChangeAsync(roundId, data =>
        {
            var now = clock.GetUtcNow();
            var thesis = data.Round.Theses.SingleOrDefault(t => t.Id == thesisId) ?? throw new KeyNotFoundException();
            thesis.Close(reason, now);
            return (RoundStatistics.Build(data, strategy, now),
                new RoundChange(roundId, admin.Id, RoundAction.ThesisClosed, now, thesis.Student.StudentCode),
                new Notification(thesis.Student.Id, NotificationType.Result,
                    $"Đồ án đã kết thúc, không bảo vệ. Lý do: {thesis.IneligibilityReason}", now));
        }, token);
    }
}