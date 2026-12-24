namespace ThesisManagement.Domain.Entities;

public sealed class Thesis : Entity
{
    private Thesis() => Result = new Result(this);

    private readonly List<FinalReport> _reports = [];
    private readonly List<ChatBox> _chats = [];

    internal Thesis(StudentRound enrollment, Lecturer supervisor, DateTimeOffset createdAt)
    {
        CreatedAt = createdAt;
        Student = enrollment.Student;
        Round = enrollment.Round;
        Supervisor = supervisor;
        _chats.Add(new ChatBox(this, supervisor, createdAt));
        _progress.AddRange([
            new ProgressStage(this, MilestoneType.FirstProgress, createdAt),
            new ProgressStage(this, MilestoneType.SecondProgress, createdAt)
        ]);
        Result = new Result(this);
    }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? EligibleAt { get; private set; }
    public string? IneligibilityReason { get; private set; }
    public DateTimeOffset? IneligibleAt { get; private set; }
    public Student Student { get; private set; } = null!;
    public Lecturer Supervisor { get; private set; } = null!;
    public ThesisRound Round { get; private set; } = null!;
    public ChatBox Chat => _chats.Single(c => c.LecturerId == Supervisor.Id);
    public ChatBox? ReviewerChat => _chats.SingleOrDefault(c => c.LecturerId != Supervisor.Id);
    private readonly List<ProgressStage> _progress = [];
    public IReadOnlyList<ProgressStage> Progress => _progress.OrderBy(p => p.Stage).ToList().AsReadOnly();
    public IReadOnlyList<FinalReport> Reports => _reports.OrderBy(r => r.Version).ToList().AsReadOnly();
    public FinalReport? OfficialReport => _reports.MaxBy(r => r.Version);
    public ReviewAssignment? Review { get; private set; }
    public Committee? Committee { get; private set; }
    public Result Result { get; private set; } = null!;
    public ThesisStatus Status => Result.IsPublished ? ThesisStatus.Published : _status;
    private ThesisStatus _status;

    public bool CanSubmitFinal(DateTimeOffset now) =>
        Student.Status == AccountStatus.Active && Round.StatusAt(now) == RoundStatus.Open &&
        now >= Round.Date(MilestoneType.RegistrationStart) &&
        Status is ThesisStatus.InProgress or ThesisStatus.FinalSubmitted &&
            _progress.Count == 2 && _progress.All(p => p.IsPublished && now >= p.PublishedAt) &&
            !Round.GetMilestone(MilestoneType.FinalReport).IsPassed(now) &&
            (OfficialReport is null || now >= OfficialReport.SubmittedAt);

    public void SubmitFinal(string title, FileRef file, DateTimeOffset now)
    {
        Round.RequireOpen(now);
        Student.RequireActive();
        Ensure(CanSubmitFinal(now), "Final submission closed.");
        _reports.Add(new FinalReport(title, file, now, Round.MaxPdfBytes, (OfficialReport?.Version ?? 0) + 1));
        _status = ThesisStatus.FinalSubmitted;
    }

    public void ConfirmEligibility(DateTimeOffset now)
    {
        Round.RequireOpen(now);
        Ensure(Status == ThesisStatus.FinalSubmitted && now >= OfficialReport?.SubmittedAt, "Final report required.");
        EligibleAt = now;
        _status = ThesisStatus.Eligible;
    }

    public const int MaxIneligibilityReasonLength = 1000;

    // Quyết định khóa bản báo cáo cuối hiện tại: sau đó sinh viên không nộp lại được
    // (SubmitFinal chỉ nhận khi trạng thái là InProgress hoặc FinalSubmitted).
    public void RejectEligibility(string reason, DateTimeOffset now)
    {
        Round.RequireOpen(now);
        Ensure(Status == ThesisStatus.FinalSubmitted && now >= OfficialReport?.SubmittedAt, "Final report required.");
        Refuse(reason, now);
    }

    // UC20: quản trị kết thúc đồ án dừng trước khi bảo vệ để đợt lưu trữ được; tính 0 điểm như đồ án bị từ chối.
    public void Close(string reason, DateTimeOffset now)
    {
        Round.RequireNotArchived();
        Ensure(now >= Round.Date(MilestoneType.Publication), "Round not finished.");
        Ensure(Status is ThesisStatus.InProgress or ThesisStatus.FinalSubmitted or ThesisStatus.Eligible
            or ThesisStatus.UnderReview, "Thesis already defended.");
        Refuse(reason, now);
    }

    private void Refuse(string reason, DateTimeOffset now)
    {
        var trimmed = Required(reason);
        if (trimmed.Length > MaxIneligibilityReasonLength) throw new ArgumentException("Reason too long.");
        IneligibilityReason = trimmed;
        IneligibleAt = now;
        _status = ThesisStatus.NotEligible;
    }

    public ReviewAssignment AssignReviewer(Lecturer reviewer, DateTimeOffset now)
    {
        Round.RequireOpen(now);
        reviewer.RequireActive();
        Ensure(reviewer.Id != Supervisor.Id, "Reviewer is supervisor.");
        Ensure(Status == ThesisStatus.Eligible && Review is null && now >= EligibleAt, "Thesis not eligible.");
        Ensure(!Round.GetMilestone(MilestoneType.PeerReview).IsPassed(now), "Review period closed.");
        Review = new ReviewAssignment(Round, reviewer, now);
        _status = ThesisStatus.UnderReview;
        return Review;
    }

    public ChatBox OpenReviewerChat(DateTimeOffset now)
    {
        Round.RequireOpen(now);
        var assignment = Review ?? throw new InvalidOperationException("Reviewer required.");
        Ensure(now >= assignment.AssignedAt, "Chat predates assignment.");
        assignment.Reviewer.RequireActive();
        if (ReviewerChat is { } existing) return existing;
        var chat = new ChatBox(this, assignment.Reviewer, now);
        _chats.Add(chat);
        return chat;
    }
    // UC15: công bố kết quả thì lưu trạng thái Published để truy vấn theo trạng thái được.
    internal void MarkPublished() => _status = ThesisStatus.Published;
    public void Schedule(Committee committee, DateTimeOffset now)
    {
        Round.RequireOpen(now);
        Ensure(Status == ThesisStatus.UnderReview && now >= Review?.Evaluation?.PublishedAt,
            "Published review required.");
        Ensure(committee.Round.Id == Round.Id && committee.Start >= now &&
            !committee.Contains(Supervisor), "Invalid committee.");
        foreach (var member in committee.Members) member.Lecturer.RequireActive();
        Committee = committee;
        _status = ThesisStatus.Scheduled;
    }
}
