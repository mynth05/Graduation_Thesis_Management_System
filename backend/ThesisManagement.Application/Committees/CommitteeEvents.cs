using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Application.Committees;

public enum CommitteeAction { Created, MembersChanged }

// Sự kiện phát ra khi quản trị lập hội đồng hoặc đổi thành viên (UC13).
public sealed record CommitteeEvent(Guid CommitteeId, Guid AdminId, CommitteeAction Action,
    IReadOnlyList<Guid> MemberIds, IReadOnlyList<Guid> StudentIds, IReadOnlyList<Guid> RemovedIds,
    DateTimeOffset Start, DateTimeOffset At);

public interface ICommitteeObserver
{
    void OnChanged(CommitteeEvent change);
}

public sealed class CommitteePublisher(IEnumerable<ICommitteeObserver> observers)
{
    public void Publish(CommitteeEvent change)
    {
        foreach (var observer in observers) observer.OnChanged(change);
    }
}

public interface ICommitteeJournal
{
    void AddNotification(Notification notification);
    void AddEntry(CommitteeEvent change);
}

// Bước 7: ghi nhật ký.
public sealed class CommitteeAudit(ICommitteeJournal journal) : ICommitteeObserver
{
    public void OnChanged(CommitteeEvent change) => journal.AddEntry(change);
}

// Bước 6 và N5: thông báo cho sinh viên, thành viên hội đồng và người bị thay.
public sealed class CommitteeAlerts(ICommitteeJournal journal) : ICommitteeObserver
{
    public void OnChanged(CommitteeEvent change)
    {
        var when = $"{change.Start:dd/MM/yyyy HH:mm} (UTC)";
        var created = change.Action == CommitteeAction.Created;
        foreach (var member in change.MemberIds)
            Notify(member, created
                ? $"Bạn là thành viên hội đồng bảo vệ lúc {when}."
                : $"Hội đồng bảo vệ lúc {when} đã thay đổi thành viên, bạn là thành viên hội đồng.", change.At);
        foreach (var student in change.StudentIds)
            Notify(student, created
                ? $"Đồ án của bạn được xếp bảo vệ lúc {when}."
                : $"Hội đồng bảo vệ đồ án của bạn lúc {when} đã thay đổi thành viên.", change.At);
        foreach (var removed in change.RemovedIds)
            Notify(removed, $"Bạn không còn là thành viên hội đồng bảo vệ lúc {when}.", change.At);
    }

    private void Notify(Guid recipient, string body, DateTimeOffset at) =>
        journal.AddNotification(new Notification(recipient, NotificationType.Defense, body, at));
}