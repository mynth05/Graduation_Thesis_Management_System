using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Application.Defense;

// Sự kiện phát ra khi giảng viên hướng dẫn quyết định cho hoặc không cho bảo vệ (UC09).
public sealed record DefenseEvent(Guid ThesisId, Guid ActorId, Guid StudentId,
    IReadOnlyList<Guid> AdminIds, ThesisStatus Status, DateTimeOffset At, string? Reason);

public interface IDefenseObserver
{
    void OnDecided(DefenseEvent change);
}

public sealed class DefensePublisher(IEnumerable<IDefenseObserver> observers)
{
    public void Publish(DefenseEvent change)
    {
        foreach (var observer in observers) observer.OnDecided(change);
    }
}

public interface IDefenseJournal
{
    void AddNotification(Notification notification);
    void AddEntry(DefenseEvent change);
}

// Ghi nhật ký quyết định bảo vệ.
public sealed class DefenseAudit(IDefenseJournal journal) : IDefenseObserver
{
    public void OnDecided(DefenseEvent change) => journal.AddEntry(change);
}

// Thông báo kết quả cho sinh viên và quản trị phụ trách.
public sealed class DefenseAlerts(IDefenseJournal journal) : IDefenseObserver
{
    public void OnDecided(DefenseEvent change)
    {
        var body = change.Status switch
        {
            TThesisStatus.NotEligible => "Đồ án không được bảo vệ.",
            ThesisStatus.NotEligible => $"Đồ án không được bảo vệ. Lý do: {change.Reason}",
            _ => throw new ArgumentOutOfRangeException(nameof(change))
        };
        var reason = change.Status == ThesisStatus.NotEligible ? $" Lý do: {change.Reason}" : "";
        foreach (var recipient in change.AdminIds.Prepend(change.StudentId).Distinct())
            journal.AddNotification(new Notification(recipient, NotificationType.Defense,
                $"{body}{(recipient == change.StudentId ? reason : "")} ({change.ThesisId})", change.At));
    }
}
