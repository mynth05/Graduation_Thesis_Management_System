using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Application.PeerReview;

// Sự kiện phát ra khi giảng viên phản biện lưu nháp hoặc công bố đánh giá (UC12).
public sealed record ReviewEvaluationEvent(Guid ThesisId, Guid ReviewerId, Guid StudentId,
    IReadOnlyList<Guid> AdminIds, bool Published, DateTimeOffset At);

public interface IReviewEvaluationObserver
{
    void OnChanged(ReviewEvaluationEvent change);
}

public sealed class ReviewEvaluationPublisher(IEnumerable<IReviewEvaluationObserver> observers)
{
    public void Publish(ReviewEvaluationEvent change)
    {
        foreach (var observer in observers) observer.OnChanged(change);
    }
}

public interface IReviewEvaluationJournal
{
    void AddNotification(Notification notification);
    void AddEntry(ReviewEvaluationEvent change);
}

// Ghi nhật ký mọi lần lưu nháp và công bố.
public sealed class ReviewEvaluationAudit(IReviewEvaluationJournal journal) : IReviewEvaluationObserver
{
    public void OnChanged(ReviewEvaluationEvent change) => journal.AddEntry(change);
}

// Bước 6: chỉ thông báo khi công bố. M2: bản nháp không gửi cho sinh viên.
public sealed class ReviewEvaluationAlerts(IReviewEvaluationJournal journal) : IReviewEvaluationObserver
{
    public void OnChanged(ReviewEvaluationEvent change)
    {
        if (!change.Published) return;
        journal.AddNotification(new Notification(change.StudentId, NotificationType.Review,
            "Giảng viên phản biện đã công bố đánh giá đồ án của bạn.", change.At));
        foreach (var admin in change.AdminIds.Distinct())
            journal.AddNotification(new Notification(admin, NotificationType.Review,
                $"Đồ án {change.ThesisId} đã có đánh giá phản biện, sẵn sàng xếp hội đồng.", change.At));
    }
}