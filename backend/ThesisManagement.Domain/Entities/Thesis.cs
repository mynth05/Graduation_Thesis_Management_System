namespace ThesisManagement.Domain.Entities;

public sealed class Thesis : Entity
{
    private Thesis() { }

    private readonly List<FinalReport> _reports = [];

    internal Thesis(StudentRound enrollment, Lecturer supervisor, DateTimeOffset createdAt)
    {
        CreatedAt = createdAt;
        Student = enrollment.Student;
        Round = enrollment.Round;
        Supervisor = supervisor;
        Chat = new ChatBox(this, supervisor, createdAt);
        _progress.AddRange([
            new ProgressStage(this, MilestoneType.FirstProgress, createdAt),
            new ProgressStage(this, MilestoneType.SecondProgress, createdAt)
        ]);
        Result = new Result(this);
    }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? EligibleAt { get; private set; }
    public Student Student { get; private set; } = null!;
    public Lecturer Supervisor { get; private set; } = null!;
    public ThesisRound Round { get; private set; } = null!;
    public ChatBox Chat { get; private set; } = null!;
    public ChatBox? ReviewerChat { get; private set; }
    private readonly List<ProgressStage> _progress = [];
    public IReadOnlyList<ProgressStage> Progress => _progress.OrderBy(p => p.Stage).ToList().AsReadOnly();
    public IReadOnlyList<FinalReport> Reports => _reports.OrderBy(r => r.Version).ToList().AsReadOnly();
    public FinalReport? OfficialReport => _reports.MaxBy(r => r.Version);
    public ReviewAssignment? Review { get; private set; }
    public Committee? Committee { get; private set; }
    public Result Result { get; private set; } = null!;
    public ThesisStatus Status => Result.IsPublished ? ThesisStatus.Published : _status;
    private ThesisStatus _status;

    public void SubmitFinal(string title, FileRef file, DateTimeOffset now)
    {
        Round.RequireOpen(now);
        Student.RequireActive();
        Ensure(Status is ThesisStatus.InProgress or ThesisStatus.FinalSubmitted &&
            _progress.Count == 2 && _progress.All(p => p.IsPublished && now >= p.PublishedAt) &&
            !Round.GetMilestone(MilestoneType.FinalReport).IsPassed(now) &&
            (OfficialReport is null || now >= OfficialReport.SubmittedAt), "Final submission closed.");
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

    public ReviewAssignment AssignReviewer(Lecturer reviewer, DateTimeOffset now)
    {
        Round.RequireOpen(now);
        reviewer.RequireActive();
        Ensure(Status == ThesisStatus.Eligible && now >= EligibleAt && reviewer.Id != Supervisor.Id, "Invalid review assignment.");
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
        return ReviewerChat ??= new ChatBox(this, assignment.Reviewer, now);
    }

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
