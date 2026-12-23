namespace ThesisManagement.Domain.Entities;

public sealed record Milestone(MilestoneType Type, DateTimeOffset At)
{
    public bool IsPassed(DateTimeOffset now) => now >= At;
}

public sealed class ThesisRound : Entity
{
    private ThesisRound() { }

    public ThesisRound(string name, string academicYear, IEnumerable<Milestone> milestones, int creditLimit = 8,
        long maxPdfBytes = 100L * 1024 * 1024)
    {
        Name = Required(name);
        AcademicYear = Required(academicYear);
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
    public string AcademicYear { get; private set; } = null!;
    public DateTimeOffset? OpenedAt { get; private set; }
    public DateTimeOffset? ArchivedAt { get; private set; }
    // UC14: hạn nhập điểm mới khi quản trị mở lại; null nếu chưa mở lại lần nào.
    public DateTimeOffset? ScoreEntryReopenedUntil { get; private set; }
    public DateTimeOffset ScoreDeadline => ScoreEntryReopenedUntil ?? Date(MilestoneType.ScoreEntry);
    public int CreditLimit { get; private set; }
    public long MaxPdfBytes { get; private set; }
    private readonly List<Milestone> _milestones = [];
    public IReadOnlyList<Milestone> Milestones => _milestones.OrderBy(m => m.Type).ToList().AsReadOnly();

    private readonly List<StudentRound> _enrollments = [];
    private readonly List<SupervisionQuota> _quotas = [];
    public IReadOnlyList<StudentRound> Enrollments => _enrollments.AsReadOnly();
    public IReadOnlyList<SupervisionQuota> Quotas => _quotas.AsReadOnly();

    public RoundStatus StatusAt(DateTimeOffset now) => IsClosed(now) ? RoundStatus.Ended
        : now >= OpenedAt ? RoundStatus.Open : RoundStatus.Draft;

    public StudentRound Enroll(Student student, int? remainingCredits, DateTimeOffset now)
    {
        RequireEditable(now);
        ArgumentNullException.ThrowIfNull(student);
        Ensure(!_enrollments.Any(e => e.Student.Id == student.Id), "Student already enrolled.");
        var enrollment = new StudentRound(student, this, remainingCredits);
        _enrollments.Add(enrollment);
        return enrollment;
    }

    public SupervisionQuota SetQuota(Lecturer lecturer, int capacity, DateTimeOffset now)
    {
        RequireEditable(now);
        ArgumentNullException.ThrowIfNull(lecturer);
        var existing = _quotas.SingleOrDefault(q => q.Lecturer.Id == lecturer.Id);
        if (existing is not null)
        {
            existing.ChangeCapacity(capacity);
            return existing;
        }

        var quota = new SupervisionQuota(this, lecturer, capacity);
        _quotas.Add(quota);
        return quota;
    }

    public void Open(DateTimeOffset now)
    {
        Ensure(OpenedAt is null && now < Date(MilestoneType.RegistrationEnd), "Cannot open round.");
        Ensure(_enrollments.Any(e => e.RemainingCredits.HasValue), "Credit data required.");
        Ensure(_quotas.Count > 0, "Supervision quotas required.");
        OpenedAt = now;
    }

    public IReadOnlyList<Thesis> Theses =>
        _enrollments.Select(e => e.Thesis).OfType<Thesis>().ToList().AsReadOnly();

    // UC20 U2: đồ án còn chờ kết quả. Đồ án bị từ chối bảo vệ (UC09) đã có kết luận nên không tính.
    public IReadOnlyList<Thesis> UnsettledTheses => Theses
        .Where(t => t.Status is not (ThesisStatus.Published or ThesisStatus.NotEligible)).ToList().AsReadOnly();

    // UC20 bước 4: chuyển dữ liệu của đợt sang chỉ đọc. Cần nạp đủ đồ án của đợt trước khi gọi.
    public void Archive(DateTimeOffset now)
    {
        Ensure(ArchivedAt is null, "Round archived.");
        Ensure(OpenedAt is not null && now >= Date(MilestoneType.Publication), "Round not finished.");
        Ensure(UnsettledTheses.Count == 0, "Unpublished theses.");
        ArchivedAt = now;
    }

    internal void RequireEditable(DateTimeOffset now) =>
        Ensure(!IsClosed(now) && (OpenedAt is null || now >= OpenedAt), "Round is read-only.");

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
        RequireEditable(now);
        var current = GetMilestone(type);
        Ensure(!current.IsPassed(now) && newDate > now, "Only future milestones may be rescheduled.");
        var replacement = new Milestone(type, newDate);
        var proposed = Milestones.Select(m => m.Type == type ? replacement : m).ToArray();
        ValidateOrder(proposed);
        _milestones[_milestones.IndexOf(current)] = replacement;
    }

    public bool IsRegistrationOpen(DateTimeOffset now) =>
        StatusAt(now) == RoundStatus.Open && now >= Date(MilestoneType.RegistrationStart)
        && now < Date(MilestoneType.RegistrationEnd);

    // Đợt đã lưu trữ hoặc đã qua ngày kết thúc thì mọi thao tác ghi đều bị chặn.
    public bool IsClosed(DateTimeOffset now) => ArchivedAt is not null || now >= Date(MilestoneType.RoundEnd);
    // UC15, UC20: sau ngày kết thúc vẫn xử lý nốt kết quả được, cho đến khi đợt lưu trữ.
    internal void RequireNotArchived() => Ensure(ArchivedAt is null, "Round archived.");

    // Mở lại hạn nhập điểm đã qua, kể cả sau RoundEnd; các chức năng khác của đợt vẫn khóa.
    public void ReopenScoreEntry(DateTimeOffset until, DateTimeOffset now)
    {
        RequireNotArchived();
        Ensure(OpenedAt is not null && now >= ScoreDeadline, "Score entry still open.");
        if (until <= now) throw new ArgumentException("Deadline must be in the future.", nameof(until));
        ScoreEntryReopenedUntil = until;
    }

    internal void RequireScoreEntryOpen(DateTimeOffset now)
    {
        RequireNotArchived();
        if (ScoreEntryReopenedUntil is null) RequireOpen(now);
        Ensure(now < ScoreDeadline, "Score entry closed.");
    }

    internal void RequireOpen(DateTimeOffset now) =>
        Ensure(now >= Date(MilestoneType.RegistrationStart) && StatusAt(now) == RoundStatus.Open, "Round not open.");
}
