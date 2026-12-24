using Microsoft.EntityFrameworkCore;
using ThesisManagement.Application.Committees;
using ThesisManagement.Domain.Entities;

namespace ThesisManagement.Infrastructure.Persistence;

// UC22: chỉ trả đồ án mà giảng viên có quyền hội đồng chưa bị thu hồi.
public sealed class CommitteeDossierRepository(ThesisDbContext db) : ICommitteeDossierStore
{
    private IQueryable<Thesis> Granted(Guid lecturerId)
    {
        var ids = db.Set<AccessGrant>()
            .Where(g => g.GranteeId == lecturerId && g.Scope == AccessScope.Committee && g.RevokedAt == null)
            .Select(g => g.ThesisId);
        return db.Set<Thesis>().AsNoTrackingWithIdentityResolution()
            .Where(t => ids.Contains(t.Id))
            .Include(t => t.Student)
            .Include(t => t.Round)
            .Include(t => t.Supervisor)
            .Include(t => t.Reports)
            .Include(t => t.Committee)
            .Include(t => t.Review!).ThenInclude(r => r.Reviewer)
            .Include(t => t.Review!).ThenInclude(r => r.Evaluation)
            .AsSplitQuery();
    }

    public async Task<IReadOnlyList<Thesis>> GrantedAsync(Guid lecturerId, CancellationToken token) =>
        await Granted(lecturerId).ToListAsync(token);

    public Task<Thesis?> DossierAsync(Guid thesisId, Guid lecturerId, CancellationToken token) =>
        Granted(lecturerId).SingleOrDefaultAsync(t => t.Id == thesisId, token);
}
