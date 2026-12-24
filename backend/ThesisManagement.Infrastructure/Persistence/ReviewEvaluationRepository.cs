using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ThesisManagement.Application.PeerReview;
using ThesisManagement.Domain.Entities;

namespace ThesisManagement.Infrastructure.Persistence;

// Một dòng nhật ký lưu nháp hoặc công bố đánh giá phản biện (UC12).
internal sealed class ReviewEvaluationJournalEntry
{
    private ReviewEvaluationJournalEntry() { }

    public ReviewEvaluationJournalEntry(ReviewEvaluationEvent change)
    {
        ThesisId = change.ThesisId;
        ReviewerId = change.ReviewerId;
        Action = change.Published ? "Published" : "Draft";
        At = change.At;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid ThesisId { get; private set; }
    public Guid ReviewerId { get; private set; }
    public string Action { get; private set; } = null!;
    public DateTimeOffset At { get; private set; }
}

internal sealed class ReviewEvaluationMapping : IEntityTypeConfiguration<ReviewEvaluation>,
    IEntityTypeConfiguration<ReviewEvaluationJournalEntry>
{
    public void Configure(EntityTypeBuilder<ReviewEvaluation> b)
    {
        b.ToTable("ReviewEvaluations");
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Strengths).HasMaxLength(ReviewEvaluation.MaxPartLength);
        b.Property(x => x.Weaknesses).HasMaxLength(ReviewEvaluation.MaxPartLength);
        b.Property(x => x.Questions).HasMaxLength(ReviewEvaluation.MaxPartLength);
    }

    public void Configure(EntityTypeBuilder<ReviewEvaluationJournalEntry> b)
    {
        b.ToTable("ReviewEvaluationJournal");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Action).HasMaxLength(16);
        b.HasOne<Thesis>().WithMany().HasForeignKey(x => x.ThesisId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Lecturer>().WithMany().HasForeignKey(x => x.ReviewerId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.ThesisId, x.At });
    }
}

public sealed class ReviewEvaluationRepository(ThesisDbContext db)
    : IReviewEvaluationRepository, IReviewEvaluationJournal
{
    public void AddNotification(Notification notification) => db.Add(notification);
    public void AddEntry(ReviewEvaluationEvent change) => db.Add(new ReviewEvaluationJournalEntry(change));

    // Đồ án mà giảng viên có quyền phản biện còn hiệu lực (cấp ở UC11).
    private IQueryable<Thesis> Granted(Guid thesisId, Guid reviewerId)
    {
        var ids = db.Set<AccessGrant>()
            .Where(g => g.GranteeId == reviewerId && g.Scope == AccessScope.Review && g.RevokedAt == null)
            .Select(g => g.ThesisId);
        return db.Set<Thesis>().Where(t => t.Id == thesisId && ids.Contains(t.Id));
    }

    private static IQueryable<Thesis> WithReview(IQueryable<Thesis> query) => query
        .Include(t => t.Student)
        .Include(t => t.Round)
        .Include(t => t.Review!).ThenInclude(r => r.Reviewer)
        .Include(t => t.Review!).ThenInclude(r => r.Evaluation)
        .Include("Review._round")
        .AsSplitQuery();

    public async Task<Thesis?> ReadAsync(Guid thesisId, Guid reviewerId, CancellationToken token) =>
        await WithReview(Granted(thesisId, reviewerId)).AsNoTrackingWithIdentityResolution()
            .SingleOrDefaultAsync(token);

    public async Task<IReadOnlyList<Guid>> AdminsAsync(Guid thesisId, CancellationToken token)
    {
        var thesis = await db.Set<Thesis>().AsNoTracking().Where(t => t.Id == thesisId)
            .Select(t => new { StudentId = t.Student.Id, t.Round.AcademicYear })
            .SingleOrDefaultAsync(token) ?? throw new KeyNotFoundException();
        return await db.Roster
            .Where(r => r.UserId == thesis.StudentId && r.AcademicYear == thesis.AcademicYear)
            .Select(r => r.AdminId).Distinct().ToListAsync(token);
    }

    public async Task<EvaluationDto> ChangeAsync(Guid thesisId, Guid reviewerId,
        Func<Thesis, EvaluationDto> change, CancellationToken token)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        try
        {
            var roundId = await Granted(thesisId, reviewerId).Select(t => t.Round.Id).SingleOrDefaultAsync(token);
            if (roundId == Guid.Empty) throw new KeyNotFoundException();
            // Khóa cùng dòng Rounds như UC08, UC09 để thứ tự khóa thống nhất.
            await db.Database.SqlQuery<Guid>($"SELECT Id FROM Rounds WHERE Id = {roundId} FOR UPDATE")
                .ToListAsync(token);
            // Đọc lại sau khi giữ khóa: quyền có thể đã bị thu hồi hoặc đánh giá đã công bố ở phiên khác.
            var thesis = await WithReview(Granted(thesisId, reviewerId)).SingleOrDefaultAsync(token)
                ?? throw new KeyNotFoundException();
            var result = change(thesis);
            // Đánh giá, thông báo và nhật ký lưu cùng một giao dịch.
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