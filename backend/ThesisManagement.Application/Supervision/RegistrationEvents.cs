using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Application.Supervision;

public sealed record RegistrationEvent(Guid RequestId, Guid ActorId, Guid RecipientId,
    RequestStatus Status, DateTimeOffset At, string? Reason);

public interface IRegistrationObserver
{
    void OnChanged(RegistrationEvent change);
}

public sealed class RegistrationPublisher(IEnumerable<IRegistrationObserver> observers)
{
    public void Publish(RegistrationEvent change)
    {
        foreach (var observer in observers) observer.OnChanged(change);
    }
}

public interface IRegistrationJournal
{
    void AddNotification(Notification notification);
    void AddEntry(RegistrationEvent change);
}

public sealed class RegistrationAudit(IRegistrationJournal journal) : IRegistrationObserver
{
    public void OnChanged(RegistrationEvent change) => journal.AddEntry(change);
}

public sealed class RegistrationAlerts(IRegistrationJournal journal) : IRegistrationObserver
{
    public void OnChanged(RegistrationEvent change)
    {
        var body = change.Status switch
        {
            RequestStatus.Pending => "Có đăng ký hướng dẫn mới.",
            RequestStatus.Approved => "Đăng ký hướng dẫn đã được duyệt.",
            RequestStatus.Rejected => $"Đăng ký hướng dẫn bị từ chối. {change.Reason}",
            _ => throw new ArgumentOutOfRangeException(nameof(change))
        };
        journal.AddNotification(new Notification(change.RecipientId, NotificationType.Registration,
            $"{body} ({change.RequestId})", change.At));
    }
}
