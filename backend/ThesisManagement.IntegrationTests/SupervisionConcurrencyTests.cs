using Microsoft.EntityFrameworkCore;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Application.Supervision;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using ThesisManagement.Infrastructure.Persistence;

namespace ThesisManagement.IntegrationTests;

public sealed class SupervisionConcurrencyTests
{
    private sealed record Actor(User User) : ICurrentUser;

    [MySqlFact]
    public async Task JournalFailureRollsBackApprovalAndNotifications()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var now = DateTimeOffset.UtcNow;
        var admin = new Admin("a", "Admin");
        var lecturer = admin.CreateLecturer("l", "Lecturer", new Department("IT"));
        var round = new ThesisRound("R", "2026", Enum.GetValues<MilestoneType>()
            .Select(type => new Milestone(type, now.AddDays((int)type).AddHours(-1))));
        var quota = round.SetQuota(lecturer, 1, now);
        var entry = round.Enroll(admin.CreateStudent("s", "Student", "001"), 8, now);
        round.Open(now);
        var request = entry.Register(quota, now);
        await using (var db = database.CreateContext())
        {
            db.Add(round);
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlRawAsync(
                "CREATE TRIGGER FailJournal BEFORE INSERT ON RegistrationJournal FOR EACH ROW " +
                "SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Journal unavailable'");
            var repository = new SupervisionRepository(db);
            var service = new SupervisionService(repository, new Actor(lecturer), TimeProvider.System,
                new RegistrationPublisher([new RegistrationAlerts(repository), new RegistrationAudit(repository)]));
            var error = await Assert.ThrowsAsync<DbUpdateException>(() =>
                service.ApproveAsync(round.Id, request.Id, default));
            Assert.Contains("Journal unavailable", error.GetBaseException().Message);
        }

        await using var check = database.CreateContext();
        Assert.Equal(RequestStatus.Pending, (await check.Set<SupervisionRequest>().SingleAsync()).Status);
        Assert.Equal(0, (await check.Quotas.SingleAsync()).Accepted);
        Assert.False(await check.Set<Thesis>().AnyAsync());
        Assert.False(await check.Set<ChatBox>().AnyAsync());
        Assert.False(await check.Set<Notification>().AnyAsync());
        Assert.False(await check.Set<RegistrationEvent>().AnyAsync());
    }

    [MySqlFact]
    public async Task TwoApprovalsForLastPlaceCommitOnlyOneThesisAndOneDecision()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var now = DateTimeOffset.UtcNow;
        var admin = new Admin("a", "Admin");
        var lecturer = admin.CreateLecturer("l", "Lecturer", new Department("IT"));
        var round = new ThesisRound("R", "2026", Enum.GetValues<MilestoneType>()
            .Select(type => new Milestone(type, now.AddDays((int)type).AddHours(-1))));
        var quota = round.SetQuota(lecturer, 1, now);
        var first = round.Enroll(admin.CreateStudent("s1", "Student", "001"), 8, now);
        var second = round.Enroll(admin.CreateStudent("s2", "Student", "002"), 7, now);
        round.Open(now);
        var one = first.Register(quota, now);
        var two = second.Register(quota, now);
        await using (var db = database.CreateContext())
        {
            db.Add(round);
            await db.SaveChangesAsync();
        }

        async Task<bool> Approve(Guid id)
        {
            await using var db = database.CreateContext();
            var repository = new SupervisionRepository(db);
            var service = new SupervisionService(repository, new Actor(lecturer), TimeProvider.System,
                new RegistrationPublisher([new RegistrationAlerts(repository), new RegistrationAudit(repository)]));
            try
            {
                await service.ApproveAsync(round.Id, id, default);
                return true;
            }
            catch (InvalidOperationException ex) when (ex.Message == "Quota exhausted.")
            {
                return false;
            }
        }

        var results = await Task.WhenAll(Approve(one.Id), Approve(two.Id));
        Assert.Single(results, success => success);
        await using var check = database.CreateContext();
        Assert.Equal(1, (await check.Quotas.SingleAsync()).Accepted);
        Assert.Equal(1, await check.Set<Thesis>().CountAsync());
        Assert.Equal(1, await check.Set<ChatBox>().CountAsync());
        Assert.Equal(2, await check.Set<ProgressStage>().CountAsync());
        Assert.Equal(1, await check.Set<SupervisionRequest>().CountAsync(r => r.Status == RequestStatus.Pending));
        Assert.Equal(RequestStatus.Approved, (await check.Set<RegistrationEvent>().SingleAsync()).Status);
        Assert.Equal(1, await check.Set<Notification>().CountAsync());
    }
}
