namespace ThesisManagement.Domain.ValueObjects;

public sealed record ScoreWeights
{
    public ScoreWeights(decimal supervisor, decimal reviewer, decimal defense)
    {
        if (supervisor < 0 || reviewer < 0 || defense < 0 || supervisor + reviewer + defense != 1m)
            throw new ArgumentException("Weights must be nonnegative and sum to one.");
        Supervisor = supervisor;
        Reviewer = reviewer;
        Defense = defense;
    }

    public decimal Supervisor { get; }
    public decimal Reviewer { get; }
    public decimal Defense { get; }
}
