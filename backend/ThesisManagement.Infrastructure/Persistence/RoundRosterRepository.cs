using Microsoft.EntityFrameworkCore;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Infrastructure.Persistence;

public sealed class RoundRosterRepository(ThesisDbContext db, ICurrentUser current) : IRoundRoster
{
    public async Task<RoundRoster> LoadAsync(string academicYear, CancellationToken cancellationToken)
    {
        if (current.User is not Admin { Status: AccountStatus.Active } admin)
            throw new UnauthorizedAccessException();

        var ids = db.Roster.Where(x => x.AdminId == admin.Id && x.AcademicYear == academicYear)
            .Select(x => x.UserId);
        var accounts = await db.DomainUsers.Where(x => ids.Contains(x.Id) && x.Status == AccountStatus.Active)
            .Include(x => ((Lecturer)x).Department)
            .ToListAsync(cancellationToken);
        return new RoundRoster(accounts.OfType<Student>().ToArray(), accounts.OfType<Lecturer>().ToArray());
    }
}
