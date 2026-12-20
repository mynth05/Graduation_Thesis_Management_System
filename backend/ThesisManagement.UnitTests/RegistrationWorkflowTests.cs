using ThesisManagement.Application.Supervision;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.UnitTests;

public sealed class RegistrationWorkflowTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FinalDecisionCannotBeReplaced(bool approve)
    {
        var now = DateTimeOffset.UnixEpoch;
        var admin = new Admin("a", "Admin");
        var round = new ThesisRound("R", "2026", Enum.GetValues<MilestoneType>()
            .Select(type => new Milestone(type, now.AddDays((int)type))));
        var entry = round.Enroll(admin.CreateStudent("s", "Student", "001"), 8, now);
        var quota = round.SetQuota(admin.CreateLecturer("l", "Lecturer", new Department("IT")), 1, now);
        round.Open(now);
        var request = entry.Register(quota, now);
        if (approve) request.Approve(now);
        else request.Reject("Không phù hợp", now);

        Assert.Throws<InvalidOperationException>(() => request.Approve(now));
        Assert.Throws<InvalidOperationException>(() => request.Reject("Khác", now));
        Assert.Equal(approve ? 1 : 0, quota.Accepted);
        Assert.Equal(approve ? null : "Không phù hợp", request.RejectionReason);
        Assert.Equal(approve, entry.Thesis is not null);
    }

    [Fact]
    public void RejectionReachesBothObserversWithCorrectRecipientAndReason()
    {
        var journal = new Journal();
        var publisher = new RegistrationPublisher([new RegistrationAudit(journal), new RegistrationAlerts(journal)]);
        var change = new RegistrationEvent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            RequestStatus.Rejected, DateTimeOffset.UnixEpoch, "Không phù hợp");
        publisher.Publish(change);
        Assert.Equal(change, Assert.Single(journal.Entries));
        var alert = Assert.Single(journal.Alerts);
        Assert.Equal(change.RecipientId, alert.RecipientId);
        Assert.Contains(change.Reason!, alert.Body);
    }

    private sealed class Journal : IRegistrationJournal
    {
        public List<RegistrationEvent> Entries { get; } = [];
        public List<Notification> Alerts { get; } = [];
        public void AddNotification(Notification notification) => Alerts.Add(notification);
        public void AddEntry(RegistrationEvent change) => Entries.Add(change);
    }
}
