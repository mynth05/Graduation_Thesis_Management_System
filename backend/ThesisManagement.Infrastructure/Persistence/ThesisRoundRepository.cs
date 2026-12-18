using System.Data;
using Microsoft.EntityFrameworkCore;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;

namespace ThesisManagement.Infrastructure.Persistence;

public sealed class ThesisRoundRepository(ThesisDbContext db) : IThesisRoundRepository
{
    public async Task<ThesisRound?> FindAsync(Guid roundId, CancellationToken cancellationToken)
    {
        // Các truy vấn tách phải đọc cùng một phiên bản của đợt.
        await using var snapshot = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var round = await db.Rounds.AsSplitQuery()
            .Include(x => x.Enrollments).ThenInclude(x => x.Student)
            .Include(x => x.Quotas).ThenInclude(x => x.Lecturer).ThenInclude(x => x.Department)
            .SingleOrDefaultAsync(x => x.Id == roundId, cancellationToken);
        await snapshot.CommitAsync(cancellationToken);
        return round;
    }

    public async Task SaveAsync(ThesisRound round, RoundChange change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(round);
        ArgumentNullException.ThrowIfNull(change);
        if (round.Id != change.RoundId)
            throw new ArgumentException("Nhật ký không thuộc đợt đang lưu.", nameof(change));

        var isNew = change.Action == RoundAction.Created;
        if (isNew != (db.Entry(round).State == EntityState.Detached))
            throw new InvalidOperationException("Cần tải đợt trong cùng phiên trước khi cập nhật.");

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            if (isNew) db.Rounds.Add(round);
            // Tăng phiên bản kể cả khi chỉ đổi tín chỉ, hạn mức hoặc mốc con.
            var revision = db.Entry(round).Property<long>("Revision");
            revision.CurrentValue = checked(revision.CurrentValue + 1);
            db.RoundChanges.Add(change);
            await db.SaveChangesAsync(acceptAllChangesOnSuccess: false, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            db.ChangeTracker.AcceptAllChanges();
        }
        catch (DbUpdateConcurrencyException exception)
        {
            db.ChangeTracker.Clear();
            throw new RoundConcurrencyException(round.Id, exception);
        }
        catch
        {
            db.ChangeTracker.Clear();
            throw;
        }
    }
}
