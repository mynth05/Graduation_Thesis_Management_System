using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Application.Supervision;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Infrastructure.Persistence;

internal sealed class RegistrationEventMapping : IEntityTypeConfiguration<RegistrationEvent>
{
    public void Configure(EntityTypeBuilder<RegistrationEvent> builder)
    {
        builder.ToTable("RegistrationJournal");
        builder.HasKey(e => new { e.RequestId, e.Status });
        builder.Property(e => e.Status).HasConversion<string>().HasMaxLength(32);
        builder.HasOne<SupervisionRequest>().WithMany().HasForeignKey(e => e.RequestId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.ActorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.RecipientId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class SupervisionRepository(ThesisDbContext db) : ISupervisionRepository, IRegistrationJournal
{
    public void AddEntry(RegistrationEvent change) => db.Add(change);
    public void AddNotification(Notification notification) => db.Add(notification);

    public async Task<IReadOnlyList<AlertDto>> AlertsAsync(Guid recipientId, CancellationToken token) =>
        await db.Set<Notification>().Where(n => n.RecipientId == recipientId && n.Type == NotificationType.Registration)
            .OrderByDescending(n => n.CreatedAt).Select(n => new AlertDto(n.Id, n.Body, n.CreatedAt)).ToListAsync(token);

    public async Task<ThesisRound> LoadAsync(Guid roundId, User actor, CancellationToken token)
    {
        await using var snapshot = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var round = await LoadCoreAsync(roundId, actor, db.Rounds.AsNoTrackingWithIdentityResolution(), token);
        await snapshot.CommitAsync(token);
        return round;
    }

    private static async Task<ThesisRound> LoadCoreAsync(Guid roundId, User actor,
        IQueryable<ThesisRound> rounds, CancellationToken token)
    {
        var student = actor is Student;
        var round = await rounds.AsSplitQuery()
            .Include(r => r.Quotas).ThenInclude(q => q.Lecturer).ThenInclude(l => l.Department)
            .Include(r => r.Enrollments.Where(e => student ? e.Student.Id == actor.Id :
                e.Requests.Any(x => x.Quota.Lecturer.Id == actor.Id))).ThenInclude(e => e.Student)
            .Include(r => r.Enrollments).ThenInclude(e => e.Requests)
            .Include(r => r.Enrollments).ThenInclude(e => e.Thesis)
            .SingleOrDefaultAsync(r => r.Id == roundId, token) ?? throw new KeyNotFoundException();
        if (student ? !round.Enrollments.Any(e => e.Student.Id == actor.Id)
            : actor is not Lecturer || !round.Quotas.Any(q => q.Lecturer.Id == actor.Id))
            throw new UnauthorizedAccessException();
        return round;
    }

    public async Task<RequestDto> ChangeAsync(Guid roundId, User actor, Func<ThesisRound, RequestDto> change,
        CancellationToken token)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        try
        {
            // Khóa trước khi đọc lại hạn mức, tín chỉ và trạng thái đăng ký.
            await db.Database.SqlQuery<Guid>($"SELECT Id FROM Rounds WHERE Id = {roundId} FOR UPDATE")
                .ToListAsync(token);
            var round = await LoadCoreAsync(roundId, actor, db.Rounds, token);
            var result = change(round);
            var revision = db.Entry(round).Property<long>("Revision");
            revision.CurrentValue = checked(revision.CurrentValue + 1);
            await db.SaveChangesAsync(false, token);
            await transaction.CommitAsync(token);
            db.ChangeTracker.AcceptAllChanges();
            return result;
        }
        catch (DbUpdateConcurrencyException ex)
        {
            db.ChangeTracker.Clear();
            throw new RoundConcurrencyException(roundId, ex);
        }
        catch
        {
            db.ChangeTracker.Clear();
            throw;
        }
    }
}
