using Microsoft.EntityFrameworkCore;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Infrastructure.Persistence;

public sealed class RoundDirectory(ThesisDbContext db, ICurrentUser current) : IRoundDirectory
{
    public async Task<IReadOnlyList<RoundSummary>> ListAsync(CancellationToken token)
    {
        var user = current.User;
        if (user.Status != AccountStatus.Active) throw new UnauthorizedAccessException();
        var rounds = user switch
        {
            Admin => db.Rounds.AsQueryable(),
            Student => db.Rounds.Where(r => r.Enrollments.Any(e => e.Student.Id == user.Id)),
            Lecturer => db.Rounds.Where(r => r.Quotas.Any(q => q.Lecturer.Id == user.Id)),
            _ => throw new UnauthorizedAccessException()
        };
        return await rounds.OrderByDescending(r => r.AcademicYear).ThenBy(r => r.Name)
            .Select(r => new RoundSummary(r.Id, r.Name, r.AcademicYear)).ToListAsync(token);
    }
}
