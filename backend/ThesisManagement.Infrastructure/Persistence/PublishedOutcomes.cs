using Microsoft.EntityFrameworkCore;
using ThesisManagement.Application.Progress;
using ThesisManagement.Domain.Entities;

namespace ThesisManagement.Infrastructure.Persistence;

// UC07: đánh giá phản biện (UC12) và điểm (UC15) đã công bố, chỉ cho sinh viên của đồ án.
public sealed class PublishedOutcomes(ThesisDbContext db, IDefenseScoreStrategy strategy) : IPublishedOutcomes
{
    public async Task<PublishedOutcome?> ReadAsync(Guid thesisId, Guid studentId, CancellationToken token)
    {
        var thesis = await db.Set<Thesis>().AsNoTracking()
            .Include(t => t.Review!).ThenInclude(r => r.Evaluation)
            .SingleOrDefaultAsync(t => t.Id == thesisId && t.Student.Id == studentId, token);
        if (thesis is null) return null;
        var review = thesis.Review?.Evaluation is { IsPublished: true } e
            ? $"Ưu điểm: {e.Strengths}\nHạn chế: {e.Weaknesses}\nCâu hỏi: {e.Questions}"
            : null;
        var result = await db.Set<Result>().AsSplitQuery().AsNoTracking().Include(r => r.Scores)
            .SingleOrDefaultAsync(r => EF.Property<Guid>(r, "ThesisId") == thesisId && r.PublishedAt != null, token);
        var grades = result?.ReadPublished(strategy);
        return review is null && grades is null ? null : new PublishedOutcome(review,
            grades is null ? null : new(grades.Supervisor, grades.Reviewer, grades.Defense, grades.Total));
    }
}
