using System.Data;
using Microsoft.EntityFrameworkCore;
using ThesisManagement.Application.Progress;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Infrastructure.Persistence;

public sealed class ReminderJob(ThesisDbContext db, TimeProvider clock, ReminderPlanner planner,
    ProgressPublisher publisher) : IReminderJob
{
    public async Task<int> RunAsync(CancellationToken token)
    {
        var now = clock.GetUtcNow();
        var cutoff = planner.Horizon > (DateTimeOffset.MaxValue - now).TotalDays
            ? DateTimeOffset.MaxValue : now.AddDays(planner.Horizon);
        var ids = await db.Rounds.Where(r => r.OpenedAt <= now && r.ArchivedAt == null &&
            ((r.ScoreEntryReopenedUntil > now && r.ScoreEntryReopenedUntil <= cutoff) ||
             r.Milestones.Any(m => m.At > now && m.At <= cutoff))).Select(r => r.Id).ToListAsync(token);
        var total = 0;
        foreach (var id in ids)
        {
            var changes = await SaveRoundAsync(id, token);
            total += changes.Count;
            foreach (var change in changes) await publisher.PublishAsync(change);
        }
        return total;
    }

    private async Task<List<ProgressEvent>> SaveRoundAsync(Guid id, CancellationToken token)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        await db.Database.SqlQuery<Guid>($"SELECT Id FROM Rounds WHERE Id = {id} FOR UPDATE").ToListAsync(token);
        var theses = await ProgressRepository.WithProgress(db.Set<Thesis>().AsNoTrackingWithIdentityResolution()
            .Where(t => t.Round.Id == id)).ToListAsync(token);
        var now = clock.GetUtcNow();
        var changes = new List<ProgressEvent>();
        foreach (var thesis in theses)
        {
            var notices = await planner.PlanAsync(thesis, now, token);
            foreach (var notice in notices)
            {
                if (await db.Set<Notification>().AnyAsync(n => n.ReminderKey == notice.ReminderKey, token))
                    continue;
                db.Add(notice);
                changes.Add(new ProgressEvent(notice));
            }
        }
        await db.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        db.ChangeTracker.Clear();
        return changes;
    }
}
