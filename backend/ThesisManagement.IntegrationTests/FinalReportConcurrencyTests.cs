using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using ThesisManagement.Application.Progress;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using ThesisManagement.Domain.ValueObjects;
using ThesisManagement.Infrastructure.Persistence;

namespace ThesisManagement.IntegrationTests;

public sealed class FinalReportConcurrencyTests
{
    [MySqlFact]
    public async Task SubmissionWaitsForThesisLockAndRechecksDecisionBeforeAddingVersion()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var now = new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);
        var admin = new Admin("admin", "Admin");
        var round = new ThesisRound("R", "2026", Enum.GetValues<MilestoneType>()
            .Select(type => new Milestone(type, now.AddDays((int)type))));
        var entry = round.Enroll(admin.CreateStudent("student", "Student", "001"), 5, now);
        var quota = round.SetQuota(admin.CreateLecturer("lecturer", "Lecturer", new Department("IT")), 1, now);
        round.Open(now);
        var thesis = entry.Register(quota, now).Approve(now);
        var pdf = new FileRef("report.pdf", "application/pdf", 1024, "test");
        foreach (var stage in thesis.Progress)
        {
            stage.Submit(pdf, now);
            stage.CommentOnProgress("Đã nhận xét", now);
            stage.PublishComment(now);
        }
        thesis.SubmitFinal("A", pdf, now);
        var original = thesis.OfficialReport!.Id;
        await using (var seed = database.CreateContext())
        {
            seed.Add(round);
            await seed.SaveChangesAsync();
        }

        await using var reviewer = database.CreateContext();
        await using var transaction = await reviewer.Database.BeginTransactionAsync();
        await reviewer.Database.SqlQuery<Guid>($"SELECT Id FROM Theses WHERE Id = {thesis.Id} FOR UPDATE")
            .ToListAsync();
        var pending = await reviewer.Set<Thesis>().Include(t => t.Round).Include(t => t.Reports).SingleAsync();
        await using var writer = database.CreateContext();
        await writer.Database.OpenConnectionAsync();
        await writer.Database.ExecuteSqlRawAsync("SET SESSION innodb_lock_wait_timeout = 1");
        var repository = new ProgressRepository(writer, new ProgressPublisher([]));
        var entered = false;
        Task<Guid> Submit() => repository.ChangeAsync<Guid>(thesis.Id, false, current =>
        {
            entered = true;
            current.SubmitFinal("B", pdf, now);
            return (current.OfficialReport!.Id, null);
        }, default);

        var timeout = await Assert.ThrowsAsync<MySqlException>(Submit);
        Assert.Equal(1205, timeout.Number);
        Assert.False(entered);
        pending.ConfirmEligibility(now);
        await reviewer.SaveChangesAsync();
        await transaction.CommitAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(Submit);
        Assert.True(entered);
        await using var check = database.CreateContext();
        var saved = await check.Set<Thesis>().Include(t => t.Reports).SingleAsync();
        Assert.Equal(ThesisStatus.Eligible, saved.Status);
        Assert.Equal(original, Assert.Single(saved.Reports).Id);
    }
}
