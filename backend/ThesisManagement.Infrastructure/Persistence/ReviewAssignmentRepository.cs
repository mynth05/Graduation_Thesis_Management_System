using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ThesisManagement.Application.PeerReview;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Infrastructure.Persistence;

// Một dòng nhật ký phân công phản biện (UC10).
internal sealed class ReviewAssignmentJournalEntry
{
    private ReviewAssignmentJournalEntry() { }

    public ReviewAssignmentJournalEntry(ReviewAssignedEvent change)
    {
        ThesisId = change.ThesisId;
        AdminId = change.AdminId;
        ReviewerId = change.ReviewerId;
        At = change.At;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid ThesisId { get; private set; }
    public Guid AdminId { get; private set; }
    public Guid ReviewerId { get; private set; }
    public DateTimeOffset At { get; private set; }
}

internal sealed class ReviewAssignmentMapping : IEntityTypeConfiguration<ReviewAssignment>,
    IEntityTypeConfiguration<ReviewAssignmentJournalEntry>
{
    public void Configure(EntityTypeBuilder<ReviewAssignment> b)
    {
        b.ToTable("ReviewAssignments");
        b.Property(x => x.Id).ValueGeneratedNever();
        b.HasOne(x => x.Reviewer).WithMany().HasForeignKey("ReviewerId").IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ThesisRound>("_round").WithMany().HasForeignKey("RoundId").IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
        // Đánh giá phản biện (UC12) lưu bảng riêng, một-một với phân công.
        b.HasOne(x => x.Evaluation).WithOne().HasForeignKey<ReviewEvaluation>("ReviewAssignmentId")
            .IsRequired().OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<ReviewAssignmentJournalEntry> b)
    {
        b.ToTable("ReviewAssignmentJournal");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.HasOne<Thesis>().WithMany().HasForeignKey(x => x.ThesisId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Admin>().WithMany().HasForeignKey(x => x.AdminId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Lecturer>().WithMany().HasForeignKey(x => x.ReviewerId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.ThesisId, x.At });
    }
}

public sealed class ReviewAssignmentRepository(ThesisDbContext db)
    : IReviewAssignmentRepository, IReviewAssignmentJournal
{
    public void AddNotification(Notification notification) => db.Add(notification);
    public void AddEntry(ReviewAssignedEvent change) => db.Add(new ReviewAssignmentJournalEntry(change));

    private IQueryable<Thesis> Theses => db.Set<Thesis>().AsSplitQuery()
        .Include(t => t.Student)
        .Include(t => t.Supervisor)
        .Include(t => t.Round)
        .Include(t => t.Reports)
        .Include(t => t.Review!).ThenInclude(r => r.Reviewer);

    // Người dùng thuộc phạm vi của quản trị trong một năm học.
    private IQueryable<Guid> Managed(Guid adminId, string academicYear) =>
        db.Roster.Where(r => r.AdminId == adminId && r.AcademicYear == academicYear).Select(r => r.UserId);

    private async Task<string> YearAsync(Guid roundId, CancellationToken token) =>
        await db.Rounds.Where(r => r.Id == roundId).Select(r => r.AcademicYear).SingleOrDefaultAsync(token)
        ?? throw new KeyNotFoundException();

    public async Task<IReadOnlyList<Thesis>> WaitingAsync(Guid roundId, Guid adminId, CancellationToken token)
    {
        var managed = Managed(adminId, await YearAsync(roundId, token));
        return await Theses.AsNoTrackingWithIdentityResolution()
            .Where(t => t.Round.Id == roundId && managed.Contains(t.Student.Id) &&
                EF.Property<ThesisStatus>(t, "_status") == ThesisStatus.Eligible)
            .ToListAsync(token);
    }

    public async Task<IReadOnlyList<Lecturer>> LecturersAsync(Guid roundId, Guid adminId, CancellationToken token)
    {
        var managed = Managed(adminId, await YearAsync(roundId, token));
        return await db.DomainUsers.OfType<Lecturer>().AsNoTracking()
            .Include(l => l.Department)
            .Where(l => managed.Contains(l.Id) && l.Status == AccountStatus.Active)
            .ToListAsync(token);
    }

    public async Task<ReviewAssignmentDto> AssignAsync(Guid thesisId, Guid reviewerId, Guid adminId,
        Func<Thesis, Lecturer, ReviewAssignmentDto> assign, CancellationToken token)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        try
        {
            // Khóa dòng đồ án để hai quản trị không cùng phân công một đồ án.
            await db.Database.SqlQuery<Guid>($"SELECT Id FROM Theses WHERE Id = {thesisId} FOR UPDATE")
                .ToListAsync(token);
            var thesis = await Theses.Include("_chats")
                .Include(t => t.Progress).Include("Progress._comment")
                .SingleOrDefaultAsync(t => t.Id == thesisId,             token)
                ?? throw new KeyNotFoundException();
            var managed = Managed(adminId, thesis.Round.AcademicYear);
            if (!await managed.ContainsAsync(thesis.Student.Id, token)) throw new KeyNotFoundException();
            var reviewer = await db.DomainUsers.OfType<Lecturer>()
                .SingleOrDefaultAsync(l => l.Id == reviewerId && managed.Contains(l.Id), token)
                ?? throw new KeyNotFoundException();
            var result = assign(thesis, reviewer);
            // Đồ án, phân công, box chat, thông báo và nhật ký lưu cùng một giao dịch.
            await db.SaveChangesAsync(token);
            await transaction.CommitAsync(token);
            return result;
        }
        catch
        {
            db.ChangeTracker.Clear();
            throw;
        }
    }
}