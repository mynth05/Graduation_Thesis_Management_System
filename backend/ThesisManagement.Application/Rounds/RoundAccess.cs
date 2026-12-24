using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Application.Rounds;

internal static class RoundAccess
{
    public static User ActiveUser(ICurrentUser current)
    {
        var user = current.User;
        if (user is null || user.Status != AccountStatus.Active)
            throw new UnauthorizedAccessException();
        return user;
    }

    public static Admin Admin(ICurrentUser current) =>
        ActiveUser(current) as Admin ?? throw new UnauthorizedAccessException();

    public static async Task<ThesisRound> RequireAsync(this IThesisRoundRepository repository, Guid roundId,
        CancellationToken cancellationToken) =>
        await repository.FindAsync(roundId, cancellationToken) ?? throw new KeyNotFoundException("Round not found.");

    public static StudentRound Enrollment(ThesisRound round, Guid studentId) =>
        round.Enrollments.SingleOrDefault(e => e.Student.Id == studentId)
        ?? throw new KeyNotFoundException("Student not enrolled in this round.");
}
