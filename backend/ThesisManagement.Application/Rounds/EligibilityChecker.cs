using ThesisManagement.Domain.Entities;

namespace ThesisManagement.Application.Rounds;

public sealed class EligibilityChecker(IThesisRoundRepository repository, ICurrentUser current)
    : IEligibilityChecker
{
    public async Task<EligibilityDto> CheckAsync(Guid roundId, Guid studentId, CancellationToken cancellationToken = default)
    {
        var user = RoundAccess.ActiveUser(current);
        if (user is not Admin && (user is not Student || user.Id != studentId))
            throw new UnauthorizedAccessException();

        var round = await repository.RequireAsync(roundId, cancellationToken);
        return Describe(RoundAccess.Enrollment(round, studentId));
    }

    public async Task<IReadOnlyList<EligibilityDto>> ListAsync(Guid roundId, CancellationToken cancellationToken = default)
    {
        RoundAccess.Admin(current);
        var round = await repository.RequireAsync(roundId, cancellationToken);
        return round.Enrollments.Select(Describe).ToArray();
    }

    internal static EligibilityDto Describe(StudentRound entry) =>
        new(entry.Round.Id, entry.Student.Id, entry.Student.StudentCode, entry.RemainingCredits,
            entry.Round.CreditLimit, entry.Eligibility);
}
