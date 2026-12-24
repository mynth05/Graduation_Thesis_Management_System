using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ThesisManagement.Application.PeerReview;
using ThesisManagement.Domain.Entities;

namespace ThesisManagement.Infrastructure.Persistence;

internal sealed class AccessGrantMapping : IEntityTypeConfiguration<AccessGrant>
{
    public void Configure(EntityTypeBuilder<AccessGrant> b)
    {
        b.ToTable("AccessGrants");
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Scope).HasConversion<string>().HasMaxLength(32);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.GranteeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Thesis>().WithMany().HasForeignKey(x => x.ThesisId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.GranteeId, x.Scope, x.ThesisId });
    }
}

// Dùng chung DbContext theo phạm vi yêu cầu, nên quyền được lưu trong cùng giao dịch phân công của UC10.
public sealed class ReviewAccessRepository(ThesisDbContext db) : IReviewAccessStore
{
    public void Add(AccessGrant grant) => db.Add(grant);

    private IQueryable<Guid> Granted(Guid lecturerId) => db.Set<AccessGrant>()
        .Where(g => g.GranteeId == lecturerId && g.Scope == AccessScope.Review && g.RevokedAt == null)
        .Select(g => g.ThesisId);

    public async Task<IReadOnlyList<Thesis>> GrantedAsync(Guid lecturerId, CancellationToken token)
    {
        var ids = Granted(lecturerId);
        return await db.Set<Thesis>().AsNoTrackingWithIdentityResolution()
            .Where(t => ids.Contains(t.Id))
            .Include(t => t.Student)
            .Include(t => t.Round)
            .Include(t => t.Reports)
            .Include(t => t.Review!)
            .AsSplitQuery()
            .ToListAsync(token);
    }

    public async Task<Thesis?> DossierAsync(Guid thesisId, Guid lecturerId, CancellationToken token)
    {
        var ids = Granted(lecturerId);
        var query = db.Set<Thesis>().AsNoTrackingWithIdentityResolution()
            .Where(t => t.Id == thesisId && ids.Contains(t.Id));
        // Dùng lại cách nạp tiến độ, nhận xét và báo cáo của phân hệ tiến độ.
        return await ProgressRepository.WithProgress(query).SingleOrDefaultAsync(token);
    }
}