using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Application.PeerReview;

// Sự kiện phát ra khi quản trị phân công giảng viên phản biện (UC10).
public sealed record ReviewAssignedEvent(Guid ThesisId, Guid AdminId, Guid ReviewerId, Guid StudentId,
    string StudentName, string ReviewerName, DateTimeOffset At);

public interface IReviewAssignmentObserver
{
    void OnAssigned(ReviewAssignedEvent change);
}

public sealed class ReviewAssignmentPublisher(IEnumerable<IReviewAssignmentObserver> observers)
{
    public void Publish(ReviewAssignedEvent change)
    {
        foreach (var observer in observers) observer.OnAssigned(change);
    }
}

public interface IReviewAssignmentJournal
{
    void AddNotification(Notification notification);
    void AddEntry(ReviewAssignedEvent change);
}

// Ghi nhật ký phân công phản biện.
public sealed class ReviewAssignmentAudit(IReviewAssignmentJournal journal) : IReviewAssignmentObserver
{
    public void OnAssigned(ReviewAssignedEvent change) => journal.AddEntry(change);
}

// Thông báo cho giảng viên phản biện và sinh viên.
public sealed class ReviewAssignmentAlerts(IReviewAssignmentJournal journal) : IReviewAssignmentObserver
{
    public void OnAssigned(ReviewAssignedEvent change)
    {
        journal.AddNotification(new Notification(change.ReviewerId, NotificationType.Review,
            $"Bạn được phân công phản biện đồ án của sinh viên {change.StudentName} ({change.ThesisId}).", change.At));
        journal.AddNotification(new Notification(change.StudentId, NotificationType.Review,
            $"Đồ án của bạn được phân công giảng viên phản biện {change.ReviewerName}.", change.At));
    }
}