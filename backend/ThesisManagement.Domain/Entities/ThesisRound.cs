namespace ThesisManagement.Domain.Entities;

public sealed record Milestone(MilestoneType Type, DateTimeOffset At)
{
    public bool IsPassed(DateTimeOffset now) => now >= At;
}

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
        ArgumentNullException.ThrowIfNull(milestones);
        var dates = milestones.ToArray();
        if (dates.Any(m => m is null))
            throw new ArgumentException("Missing milestone.", nameof(milestones));
        Array.Sort(dates, (left, right) => left.Type.CompareTo(right.Type));
        if (!dates.Select(m => m.Type).SequenceEqual(Enum.GetValues<MilestoneType>()))
            throw new ArgumentException("Each milestone is required exactly once.", nameof(milestones));
        ValidateOrder(dates);
        _milestones.AddRange(dates);
    }

    public string Name { get; private set; } = null!;
    public int CreditLimit { get; private set; }
    public long MaxPdfBytes { get; private set; }
    private readonly List<Milestone> _milestones = [];
    public IReadOnlyList<Milestone> Milestones => _milestones.OrderBy(m => m.Type).ToList().AsReadOnly();

    private static void ValidateOrder(IReadOnlyList<Milestone> dates)
    {
        for (var i = 1; i < dates.Count; i++)
            if (dates[i - 1].At >= dates[i].At)
                throw new ArgumentException($"{dates[i].Type} must follow {dates[i - 1].Type}.");
    }

    public Milestone GetMilestone(MilestoneType type)
    {
        if (!Enum.IsDefined(type)) throw new ArgumentOutOfRangeException(nameof(type));
        return _milestones.Single(m => m.Type == type);
    }

    public DateTimeOffset Date(MilestoneType type) => GetMilestone(type).At;

    public void Reschedule(MilestoneType type, DateTimeOffset newDate, DateTimeOffset now)
    {
        var current = GetMilestone(type);
        Ensure(!current.IsPassed(now) && newDate > now, "Only future milestones may be rescheduled.");
        var replacement = new Milestone(type, newDate);
        var proposed = Milestones.Select(m => m.Type == type ? replacement : m).ToArray();
        ValidateOrder(proposed);
        _milestones[_milestones.IndexOf(current)] = replacement;
    }

    public bool IsRegistrationOpen(DateTimeOffset now) =>
        now >= Date(MilestoneType.RegistrationStart) && now < Date(MilestoneType.RegistrationEnd);

    public bool IsClosed(DateTimeOffset now) => now >= Date(MilestoneType.RoundEnd);
    internal void RequireOpen(DateTimeOffset now) =>
        Ensure(now >= Date(MilestoneType.RegistrationStart) && !IsClosed(now), "Round not open.");
}
