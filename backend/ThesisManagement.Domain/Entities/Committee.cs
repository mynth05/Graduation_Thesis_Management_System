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

    internal void Assign(Lecturer lecturer) => Lecturer = lecturer;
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
        var roster = Validate(members);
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

    // UC13: lập hội đồng trong giai đoạn bảo vệ: sau hạn phản biện, kết thúc trước hạn nhập điểm, chưa diễn ra.
    public static Committee Plan(ThesisRound round, DateTimeOffset start, DateTimeOffset end,
        IEnumerable<CommitteeMember> members, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(round);
        round.RequireOpen(now);
        Ensure(start > now && start >= round.Date(MilestoneType.PeerReview) &&
            end <= round.Date(MilestoneType.ScoreEntry), "Outside defense period.");
        return new Committee(round, start, end, members);
    }

    // UC13 N5: đổi thành viên trước buổi bảo vệ, kiểm tra lại N1 và N2.
    // Sửa tại chỗ theo vai trò; trả về các giảng viên không còn trong hội đồng.
    public IReadOnlyList<Lecturer> ReplaceMembers(IEnumerable<CommitteeMember> members,
        IEnumerable<Thesis> scheduled, DateTimeOffset now)
    {
        Round.RequireOpen(now);
        Ensure(now < Start, "Defense started.");
        var roster = Validate(members);
        Ensure(scheduled.All(t => roster.All(m => m.Lecturer.Id != t.Supervisor.Id)), "Supervisor in committee.");
        var before = _members.Select(m => m.Lecturer).ToList();
        foreach (var member in _members) member.Assign(roster.Single(m => m.Role == member.Role).Lecturer);
        return before.Where(l => !Contains(l)).ToList();
    }

    // N1: đủ 3 giảng viên khác nhau, đúng một chủ tịch, một thư ký, một ủy viên, đều còn hoạt động.
    private static CommitteeMember[] Validate(IEnumerable<CommitteeMember> members)
    {
        var roster = members.ToArray();
        Ensure(roster.Select(m => m.Role).Order().SequenceEqual(Enum.GetValues<CommitteeRole>()) &&
            roster.Select(m => m.Lecturer.Id).Distinct().Count() == 3, "Invalid committee roster.");
        foreach (var member in roster) member.Lecturer.RequireActive();
        return roster;
    }
}