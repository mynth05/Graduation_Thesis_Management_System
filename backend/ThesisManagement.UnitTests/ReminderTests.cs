using ThesisManagement.Application.Progress;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using ThesisManagement.Domain.ValueObjects;

namespace ThesisManagement.UnitTests;

public sealed class ReminderTests
{
    [Theory]
    [InlineData(73, null)]
    [InlineData(72, 3)]
    [InlineData(48, null)]
    [InlineData(24, 1)]
    [InlineData(0, null)]
    [InlineData(-1, null)]
    public void OnlyPendingReminderWindowsAreSelected(int hours, int? days) =>
        Assert.Equal(days, ReminderPlanner.DaysBefore(DateTimeOffset.UnixEpoch.AddHours(hours), DateTimeOffset.UnixEpoch));

    [Fact]
    public async Task SubmissionStopsStudentReminderAndDraftDoesNotStopLecturerReminder()
    {
        var now = DateTimeOffset.UnixEpoch;
        var admin = new Admin("a", "Admin");
        var lecturer = admin.CreateLecturer("l", "Lecturer", new Department("IT"));
        var round = new ThesisRound("R", "2026", Enum.GetValues<MilestoneType>()
            .Select(t => new Milestone(t, now.AddHours((int)t * 6))));
        var entry = round.Enroll(admin.CreateStudent("s", "Student", "001"), 8, now);
        var quota = round.SetQuota(lecturer, 1, now);
        round.Open(now);
        var thesis = entry.Register(quota, now).Approve(now);
        var stage = thesis.Progress[0];
        stage.Submit(new FileRef("file.txt", "text/plain", 3, "k"), "summary", now);
        stage.CommentOnProgress("draft", now);
        var planner = new ReminderPlanner([]);
        var alerts = await planner.PlanAsync(thesis, now, default);
        Assert.DoesNotContain(alerts, a => a.ReminderKey!.Contains(":FirstProgress:"));
        Assert.Contains(alerts, a => a.RecipientId == lecturer.Id && a.ReminderKey!.Contains(":FirstComment:"));
        stage.PublishComment(now);
        Assert.Throws<InvalidOperationException>(() => stage.CommentOnProgress("edit", now));
        Assert.DoesNotContain(await planner.PlanAsync(thesis, now, default),
            a => a.ReminderKey!.Contains(":FirstComment:"));
    }
}
