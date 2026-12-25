using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Application.Progress;

public sealed record ThesisItem(Guid Id, string Student, string Round)
{
    public Guid RoundId { get; init; }
}
public sealed record VersionDto(Guid Id, int Version, string FileName, long Bytes, DateTimeOffset At,
    string? Summary, string? Title);
public sealed record CommentDto(string Content, bool Published, bool MissingSubmission);
public sealed record StageDto(int Number, DateTimeOffset Due, DateTimeOffset CommentDue,
    VersionDto[] Versions, CommentDto? Comment);
public sealed record ThesisDto(Guid Id, StageDto[] Stages, VersionDto[] FinalReports)
{
    public bool CanSubmitFinal { get; init; }
    public long MaxPdfBytes { get; init; }
    public Guid? OfficialReportId => FinalReports.MaxBy(v => v.Version)?.Id;
}
public sealed record RoomDto(Guid Id, Guid ThesisId, Guid LecturerId, bool ReadOnly)
{
    public string? Partner { get; init; }
    public string? Round { get; init; }
}
public sealed record MessageDto(Guid Id, Guid SenderId, string Body, DateTimeOffset SentAt, string? Attachment);
public sealed record NoticeDto(Guid Id, string Body, DateTimeOffset At, NotificationType Type, DateTimeOffset? ReadAt);
public sealed record PublishedScores(decimal Supervisor, decimal Reviewer, decimal Defense, decimal Total);
public sealed record PublishedOutcome(string? Review, PublishedScores? Scores);
public sealed record StudentOutcome(CommentDto? First, CommentDto? Second, PublishedOutcome? Outcome);

// Phân hệ phản biện chỉ cung cấp dữ liệu đã công bố, không trả điểm nháp.
public interface IPublishedOutcomes
{
    Task<PublishedOutcome?> ReadAsync(Guid thesisId, Guid studentId, CancellationToken token);
}

// Một điểm còn thiếu: người chấm và loại điểm.
public sealed record ScoreTask(Guid LecturerId, ScoreType Type);

public interface IScoreTasks
{
    Task<IReadOnlyList<ScoreTask>> OutstandingAsync(Guid thesisId, CancellationToken token);
}

public interface IReviewerRooms
{
    Guid Open(Thesis assignedThesis);
}

public sealed class ReviewerRooms(TimeProvider clock) : IReviewerRooms
{
    // Bên phân công tải cả các phòng, gọi trong cùng giao dịch và lưu đồ án.
    public Guid Open(Thesis assignedThesis) => assignedThesis.OpenReviewerChat(clock.GetUtcNow()).Id;
}

public sealed record ProgressEvent(Notification Notice, Guid? RoomId = null);

public interface IProgressObserver
{
    Task AfterCommitAsync(ProgressEvent change);
}

public sealed class ProgressPublisher(IEnumerable<IProgressObserver> observers)
{
    public async Task PublishAsync(ProgressEvent change)
    {
        foreach (var observer in observers) await observer.AfterCommitAsync(change);
    }
}

public interface IProgressRepository
{
    Task<ThesisItem[]> ListAsync(Guid userId, CancellationToken token);
    Task<RoomDto[]> RoomsAsync(Guid userId, DateTimeOffset now, CancellationToken token);
    Task MarkReadAsync(User actor, Guid id, DateTimeOffset now, CancellationToken token);
    Task<NoticeDto[]> NoticesAsync(Guid userId, CancellationToken token);
    Task<Thesis> ReadAsync(Guid id, bool room, CancellationToken token);
    Task<T> ChangeAsync<T>(Guid id, bool room, Func<Thesis, (T Result, ProgressEvent? Event)> update,
        CancellationToken token);
}
