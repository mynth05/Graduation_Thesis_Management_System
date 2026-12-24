using System.Data;
using Microsoft.EntityFrameworkCore;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Application.Statistics;
using ThesisManagement.Domain.Entities;

namespace ThesisManagement.Infrastructure.Persistence;

public sealed class StatisticsStore(ThesisDbContext db) : IStatisticsStore
{
    public async Task<RoundData> LoadAsync(Guid roundId, CancellationToken token)
    {
        // Các truy vấn tách phải đọc cùng một thời điểm.
        await using var snapshot = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var data = await ReadAsync(roundId, token);
        await snapshot.CommitAsync(token);
        return data;
    }

    public async Task<T> ChangeAsync<T>(Guid roundId, Func<RoundData, (T Value, RoundChange Entry,
        Notification? Notice)> change, CancellationToken token)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        try
        {
            // Khóa cùng dòng Rounds như các UC khác: không lưu trữ trong lúc đang công bố hoặc sửa điểm.
            await db.Database.SqlQuery<Guid>($"SELECT Id FROM Rounds WHERE Id = {roundId} FOR UPDATE")
                .ToListAsync(token);
            var data = await ReadAsync(roundId, token);
            var (value, entry, notice) = change(data);
            var revision = db.Entry(data.Round).Property<long>("Revision");
            revision.CurrentValue = checked(revision.CurrentValue + 1);
            db.RoundChanges.Add(entry);
            if (notice is not null) db.Add(notice);
            await db.SaveChangesAsync(token);
            await transaction.CommitAsync(token);
            return value;
        }
        catch
        {
            db.ChangeTracker.Clear();
            throw;
        }
    }

    private async Task<RoundData> ReadAsync(Guid roundId, CancellationToken token)
    {
        var round = await db.Rounds.AsSplitQuery()
            .Include(r => r.Enrollments).ThenInclude(e => e.Student)
            .Include(r => r.Quotas).ThenInclude(q => q.Lecturer)
            .Include(r => r.Enrollments).ThenInclude(e => e.Thesis!).ThenInclude(t => t.Supervisor)
            .Include(r => r.Enrollments).ThenInclude(e => e.Thesis!).ThenInclude(t => t.Reports)
            .Include(r => r.Enrollments).ThenInclude(e => e.Thesis!).ThenInclude(t => t.Progress)
                .ThenInclude(p => p.Versions)
            .Include("Enrollments.Thesis.Progress._comment")
            .SingleOrDefaultAsync(r => r.Id == roundId, token) ?? throw new KeyNotFoundException();
        var ids = round.Theses.Select(t => t.Id).ToArray();
        var results = await db.Set<Result>().AsSplitQuery().Include(r => r.Scores).ThenInclude(s => s.Examiner)
            .Where(r => ids.Contains(EF.Property<Guid>(r, "ThesisId"))).ToListAsync(token);
        return new(round, results.ToDictionary(r => db.Entry(r).Property<Guid>("ThesisId").CurrentValue));
    }
}