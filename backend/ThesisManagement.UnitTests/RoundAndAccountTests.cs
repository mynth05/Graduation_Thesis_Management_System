using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using ThesisManagement.Domain.ValueObjects;

namespace ThesisManagement.UnitTests;

public sealed class RoundAndAccountTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static DateTimeOffset Day(int day) => Start.AddDays(day);
    private static Milestone[] Dates() => Enum.GetValues<MilestoneType>()
        .Select(type => new Milestone(type, Day((int)type))).ToArray();

    private readonly Admin _admin = new("admin", "Admin");

    [Fact]
    public void DisabledAdminCannotIssueAccounts()
    {
        _admin.Disable();
        Assert.Throws<InvalidOperationException>(() => _admin.CreateStudent("new", "Student", "02"));
    }

    [Fact]
    public void DuplicateDeadlineRejected()
    {
        var dates = Dates();
        dates[1] = new Milestone(MilestoneType.RegistrationEnd, Start);
        Assert.Throws<ArgumentException>(() => new ThesisRound("Invalid", "2026-2027", dates));
    }

    [Fact]
    public void WeightSumMustBeOne()
    {
        Assert.Throws<ArgumentException>(() => new ScoreWeights(0.2m, 0.2m, 0.5m));
        Assert.Throws<ArgumentException>(() => new ScoreWeights(-0.1m, 0.6m, 0.5m));
    }

    [Fact]
    public void OnlyRecipientCanAcknowledgeOnce()
    {
        var student = _admin.CreateStudent("s", "Student", "01");
        var notice = new Notification(student, NotificationType.Progress, "Due", Start);
        Assert.Throws<UnauthorizedAccessException>(() => notice.MarkRead(_admin, Start));
        notice.MarkRead(student, Day(1));
        notice.MarkRead(student, Day(2));
        Assert.Equal(Day(1), notice.ReadAt);
    }

    [Fact]
    public void RoundRequiresBothProgressDeadlines()
    {
        var dates = Dates().Where(m => m.Type != MilestoneType.SecondProgress);
        Assert.Throws<ArgumentException>(() => new ThesisRound("Incomplete", "2026-2027", dates));
    }

    [Fact]
    public void RoundRejectsNegativeCreditLimit()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ThesisRound("Invalid", "2026-2027", Dates(), -1));
    }
}
