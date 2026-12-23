using Microsoft.EntityFrameworkCore;
using ThesisManagement.Application.Progress;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Infrastructure.Persistence;

// UC06, UC14: điểm còn thiếu của đồ án đã xếp hội đồng, theo người chấm và loại điểm.
public sealed class ScoreTasks(ThesisDbContext db) : IScoreTasks
{
    public async Task<IReadOnlyList<ScoreTask>> OutstandingAsync(Guid thesisId, CancellationToken token)
    {
        // Nạp có theo dõi để Result nối với đồ án qua khóa ngoại.
        var thesis = await db.Set<Thesis>()
            .Include(t => t.Supervisor)
            .Include(t => t.Review!).ThenInclude(r => r.Reviewer)
            .Include(t => t.Committee!).ThenInclude(c => c.Members).ThenInclude(m => m.Lecturer)
            .AsSplitQuery().SingleAsync(t => t.Id == thesisId, token);
        if (thesis.Status != ThesisStatus.Scheduled) return [];
        var result = await db.Set<Result>().AsSplitQuery().Include(r => r.Scores).ThenInclude(s => s.Examiner)
            .SingleOrDefaultAsync(r => EF.Property<Guid>(r, "ThesisId") == thesisId, token) ?? thesis.Result;
        return result.MissingScores().Where(s => s.Examiner.Status == AccountStatus.Active)
            .Select(s => new ScoreTask(s.Examiner.Id, s.Type)).ToArray();
    }
}
