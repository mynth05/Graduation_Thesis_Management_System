namespace ThesisManagement.Domain.Entities;

public sealed class CommitteeMember
{
    private CommitteeMember() { }

    public CommitteeMember(Lecturer lecturer, CommitteeRole role)
    {
        Lecturer = lecturer ?? throw new ArgumentNullException(nameof(lecturer));
        Role = role;
    }

    public Lecturer Lecturer { get; private set; } = null!;
    public CommitteeRole Role { get; private set; }
}

public sealed class Committee : Entity
{
    private Committee() { }

    public Committee(ThesisRound round, DateTimeOffset start, DateTimeOffset end,
        IEnumerable<CommitteeMember> members)
    {
        Round = round ?? throw new ArgumentNullException(nameof(round));
        Ensure(start < end && end <= round.Date(MilestoneType.RoundEnd) &&
            start >= round.Date(MilestoneType.RegistrationStart), "Invalid defense interval.");
        var roster = members.ToArray();
        Ensure(roster.Select(m => m.Role).Order().SequenceEqual(Enum.GetValues<CommitteeRole>()) &&
            roster.Select(m => m.Lecturer.Id).Distinct().Count() == 3, "Invalid committee roster.");
        foreach (var member in roster) member.Lecturer.RequireActive();
        _members.AddRange(roster);
        Start = start;
        End = end;
    }

    public ThesisRound Round { get; private set; } = null!;
    public DateTimeOffset Start { get; private set; }
    public DateTimeOffset End { get; private set; }
    private readonly List<CommitteeMember> _members = [];
    public IReadOnlyList<CommitteeMember> Members => _members.AsReadOnly();
    public bool Contains(Lecturer lecturer) => Members.Any(m => m.Lecturer.Id == lecturer.Id);
    public bool ConflictsWith(Committee other) => Id != other.Id && Start < other.End &&
        other.Start < End && Members.Any(m => other.Contains(m.Lecturer));
}
