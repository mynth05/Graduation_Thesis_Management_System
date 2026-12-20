namespace ThesisManagement.Application.Rounds;

public sealed record RoundSummary(Guid Id, string Name, string AcademicYear);

public interface IRoundDirectory
{
    Task<IReadOnlyList<RoundSummary>> ListAsync(CancellationToken token);
}
