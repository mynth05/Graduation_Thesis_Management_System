namespace ThesisManagement.Domain.Entities;

public sealed record Milestone(MilestoneType Type, DateTimeOffset At);

public sealed class ThesisRound : Entity
{
    private ThesisRound() { }

    public ThesisRound(string name, IEnumerable<Milestone> milestones, int creditLimit = 8,
        long maxPdfBytes = 100L * 1024 * 1024)
    {
        Name = Required(name);
        ArgumentOutOfRangeException.ThrowIfNegative(creditLimit);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxPdfBytes);
        CreditLimit = creditLimit;
        MaxPdfBytes = maxPdfBytes;
        var dates = milestones.OrderBy(m => m.Type).ToArray();
        if (!dates.Select(m => m.Type).SequenceEqual(Enum.GetValues<MilestoneType>()) ||
            dates.Zip(dates.Skip(1)).Any(pair => pair.First.At >= pair.Second.At))
            throw new ArgumentException("Each milestone is required once in chronological order.");
        _milestones.AddRange(dates);
    }

    public string Name { get; private set; } = null!;
    public int CreditLimit { get; private set; }
    public long MaxPdfBytes { get; private set; }
    private readonly List<Milestone> _milestones = [];
    public IReadOnlyList<Milestone> Milestones => _milestones.AsReadOnly();
    public DateTimeOffset Date(MilestoneType type) => Milestones.Single(m => m.Type == type).At;
    public bool IsClosed(DateTimeOffset now) => now >= Date(MilestoneType.RoundEnd);
    internal void RequireOpen(DateTimeOffset now) =>
        Ensure(now >= Date(MilestoneType.RegistrationStart) && !IsClosed(now), "Round not open.");
}
