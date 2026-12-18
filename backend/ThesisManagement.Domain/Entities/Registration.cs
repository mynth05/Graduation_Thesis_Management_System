namespace ThesisManagement.Domain.Entities;

public sealed class StudentRound : Entity
{
    private StudentRound() { }

    private readonly List<SupervisionRequest> _requests = [];

    internal StudentRound(Student student, ThesisRound round, int? remainingCredits)
    {
        Student = student ?? throw new ArgumentNullException(nameof(student));
        Round = round ?? throw new ArgumentNullException(nameof(round));
        SetCredits(remainingCredits);
    }

    public Student Student { get; private set; } = null!;
    public ThesisRound Round { get; private set; } = null!;
    public int? RemainingCredits { get; private set; }
    public EligibilityStatus Eligibility { get; private set; }
    public bool IsEligible => Eligibility == EligibilityStatus.Eligible;

    public void UpdateCredits(int remainingCredits, DateTimeOffset now)
    {
        Round.RequireEditable(now);
        SetCredits(remainingCredits);
    }

    private void SetCredits(int? credits)
    {
        if (credits < 0) throw new ArgumentOutOfRangeException(nameof(credits));
        RemainingCredits = credits;
        Eligibility = credits is null ? EligibilityStatus.MissingCredits
            : credits <= Round.CreditLimit ? EligibilityStatus.Eligible : EligibilityStatus.ExcessCredits;
    }
    public IReadOnlyList<SupervisionRequest> Requests => _requests.OrderBy(r => r.Sequence).ToList().AsReadOnly();
    public SupervisionRequest? LatestRequest => _requests.MaxBy(r => r.Sequence);
    public Thesis? Thesis { get; private set; }

    public SupervisionRequest Register(SupervisionQuota quota, DateTimeOffset now, string? message = null)
    {
        ArgumentNullException.ThrowIfNull(quota);
        Student.RequireActive();
        quota.Lecturer.RequireActive();
        Ensure(quota.Round.Id == Round.Id && IsEligible, "Invalid round or excess credits.");
        Ensure(Round.IsRegistrationOpen(now), "Registration closed.");
        Ensure(Thesis is null && LatestRequest?.Status != RequestStatus.Pending, "Already registered.");
        Ensure(LatestRequest is null || now >= LatestRequest.DecidedAt, "Backdated request.");
        quota.RequireRoom();
        var request = new SupervisionRequest(this, quota, now, (LatestRequest?.Sequence ?? 0) + 1, message);
        _requests.Add(request);
        return request;
    }

    internal Thesis Assign(SupervisionRequest request, DateTimeOffset now)
    {
        Ensure(request == LatestRequest && Thesis is null && IsEligible, "Invalid request or ineligible student.");
        request.Quota.Reserve();
        return Thesis = new Thesis(this, request.Quota.Lecturer, now);
    }
}

public sealed class SupervisionQuota : Entity
{
    private SupervisionQuota() { }

    internal SupervisionQuota(ThesisRound round, Lecturer lecturer, int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        Round = round ?? throw new ArgumentNullException(nameof(round));
        Lecturer = lecturer ?? throw new ArgumentNullException(nameof(lecturer));
        Capacity = capacity;
    }

    public ThesisRound Round { get; private set; } = null!;
    public Lecturer Lecturer { get; private set; } = null!;
    public int Capacity { get; private set; }
    public int Accepted { get; private set; }

    public bool HasRoom => Accepted < Capacity;

    internal void ChangeCapacity(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        Ensure(capacity >= Accepted, "Quota below accepted count.");
        Capacity = capacity;
    }

    internal void RequireRoom() => Ensure(HasRoom, "Quota exhausted.");

    internal void Reserve()
    {
        RequireRoom();
        Accepted++;
    }
}

public sealed class SupervisionRequest : Entity
{
    private SupervisionRequest() { }

    internal SupervisionRequest(StudentRound enrollment, SupervisionQuota quota, DateTimeOffset createdAt,
        int sequence, string? message)
    {
        Enrollment = enrollment;
        Quota = quota;
        CreatedAt = createdAt;
        Sequence = sequence;
        Message = string.IsNullOrWhiteSpace(message) ? null : message.Trim();
    }

    public StudentRound Enrollment { get; private set; } = null!;
    public SupervisionQuota Quota { get; private set; } = null!;
    public DateTimeOffset CreatedAt { get; private set; }
    public int Sequence { get; private set; }
    public string? Message { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }
    public RequestStatus Status { get; private set; }
    public string? RejectionReason { get; private set; }

    private void RequirePending(DateTimeOffset now)
    {
        Enrollment.Round.RequireOpen(now);
        Ensure(Status == RequestStatus.Pending && now >= CreatedAt, "Request unavailable.");
    }

    public void Reject(string reason, DateTimeOffset now)
    {
        RequirePending(now);
        Quota.Lecturer.RequireActive();
        RejectionReason = Required(reason);
        DecidedAt = now;
        Status = RequestStatus.Rejected;
    }

    public Thesis Approve(DateTimeOffset now)
    {
        RequirePending(now);
        Enrollment.Student.RequireActive();
        Quota.Lecturer.RequireActive();
        var thesis = Enrollment.Assign(this, now);
        DecidedAt = now;
        Status = RequestStatus.Approved;
        return thesis;
    }
}
