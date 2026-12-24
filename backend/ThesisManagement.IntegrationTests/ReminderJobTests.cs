using Microsoft.EntityFrameworkCore;
using ThesisManagement.Application.Progress;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using ThesisManagement.Infrastructure.Persistence;

namespace ThesisManagement.IntegrationTests;

public sealed class ReminderJobTests
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Probe(MySqlDatabase database) : IProgressObserver
    {
        public List<Guid> Delivered { get; } = [];

        public async Task AfterCommitAsync(ProgressEvent change)
        {
            await using var check = database.CreateContext();
            Assert.True(await check.Set<Notification>().AnyAsync(n => n.Id == change.Notice.Id));
            lock (Delivered) Delivered.Add(change.Notice.Id);
        }
    }

    [MySqlFact]
    public async Task CustomHorizonFindsFiveDayDeadlineAndDeduplicatesAcrossRestarts()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var now = DateTimeOffset.UnixEpoch.AddYears(56);
        var admin = new Admin("admin", "Admin");
        var round = new ThesisRound("Test", "2026", Enum.GetValues<MilestoneType>()
            .Select(t => new Milestone(t, now.AddDays((int)t * 3 - 1))));
        var student = admin.CreateStudent("student", "Student", "001");
        var entry = round.Enroll(student, 8, now);
        var quota = round.SetQuota(admin.CreateLecturer("l", "L", new Department("IT")), 1, now);
        round.Open(now);
        entry.Register(quota, now).Approve(now);
        await using (var seed = database.CreateContext())
        {
            seed.Add(round);
            await seed.SaveChangesAsync();
        }

        var probe = new Probe(database);
        async Task<int> Run(params int[] days)
        {
            await using var db = database.CreateContext();
            var planner = new ReminderPlanner([], new ReminderSchedule(days));
            return await new ReminderJob(db, new Clock(now), planner, new ProgressPublisher([probe])).RunAsync(default);
        }

        Assert.Equal(0, await Run(3, 1));
        Assert.Equal(1, (await Task.WhenAll(Run(5, 5), Run(5, 2))).Sum());
        Assert.Equal(0, await Run(5));
        Assert.Single(probe.Delivered);
        await using var check = database.CreateContext();
        var notice = await check.Set<Notification>().SingleAsync();
        Assert.Equal(student.Id, notice.RecipientId);
        Assert.Contains(":FirstProgress:", notice.ReminderKey!);
    }

    [MySqlFact]
    public async Task ConcurrentJobsNotifyOncePerWindowAfterCommitAndFollowRescheduling()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var now = new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);
        var clock = new Clock(now);
        var admin = new Admin("a", "Admin");
        var lecturer = admin.CreateLecturer("l", "Lecturer", new Department("IT"));
        var round = new ThesisRound("R", "2026", Enum.GetValues<MilestoneType>()
            .Select(t => new Milestone(t, now.AddDays((int)t * 2 - 1))));
        var entry = round.Enroll(admin.CreateStudent("s", "Student", "001"), 8, now);
        var quota = round.SetQuota(lecturer, 1, now);
        round.Open(now);
        entry.Register(quota, now).Approve(now);
        await using (var seed = database.CreateContext())
        {
            seed.Add(round);
            await seed.SaveChangesAsync();
        }
        var probe = new Probe(database);
        async Task<int> Run()
        {
            await using var db = database.CreateContext();
            return await new ReminderJob(db, clock, new ReminderPlanner([]), new ProgressPublisher([probe]))
                .RunAsync(default);
        }

        Assert.Equal(1, (await Task.WhenAll(Run(), Run())).Sum());
        Assert.Single(probe.Delivered);
        await using (var edit = database.CreateContext())
        {
            var tracked = await edit.Rounds.SingleAsync();
            tracked.Reschedule(MilestoneType.FirstProgress, now.AddDays(4), now);
            await edit.SaveChangesAsync();
        }
        Assert.Equal(0, await Run());
        clock.Now = now.AddDays(1);
        Assert.Equal(1, await Run());
        clock.Now = now.AddDays(3);
        Assert.Equal(1, await Run());
        Assert.Equal(0, await Run());
        Assert.Equal(3, probe.Delivered.Count);
    }
}
