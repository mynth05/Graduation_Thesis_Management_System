namespace ThesisManagement.Domain.Entities;

public sealed class ReviewAssignment : Entity
{
    private ReviewAssignment() { }

    private ThesisRound _round = null!;

    internal ReviewAssignment(ThesisRound round, Lecturer reviewer, DateTimeOffset assignedAt)
    {
        _round = round;
        Reviewer = reviewer;
        AssignedAt = assignedAt;
    }

    public DateTimeOffset AssignedAt { get; private set; }
    public DateTimeOffset? EvaluatedAt { get; private set; }
    public Lecturer Reviewer { get; private set; } = null!;
    public ReviewEvaluation? Evaluation { get; private set; }

    // Hạn phản biện của đợt (mốc PeerReview).
    public DateTimeOffset Deadline => _round.Date(MilestoneType.PeerReview);

    // UC12 bước 2, M2: lưu nháp ưu điểm, hạn chế, câu hỏi; sửa được nhiều lần trước khi công bố và trước hạn.
    public void Evaluate(string? strengths, string? weaknesses, string? questions, DateTimeOffset now)
    {
        RequireWritable(now);
        if (Evaluation is null) Evaluation = new ReviewEvaluation(strengths, weaknesses, questions);
        else Evaluation.Update(strengths, weaknesses, questions);
        EvaluatedAt = now;
    }

    // UC12 bước 4–5, M1: chỉ công bố khi đủ ba phần; sau khi công bố thì khóa.
    public void Publish(DateTimeOffset now)
    {
        RequireWritable(now);
        (Evaluation ?? throw new InvalidOperationException("Evaluation required.")).Publish(now);
    }

    private void RequireWritable(DateTimeOffset now)
    {
        _round.RequireOpen(now);
        Reviewer.RequireActive();
        Ensure(now >= (EvaluatedAt ?? AssignedAt), "Backdated review.");
        Ensure(Evaluation?.IsPublished != true, "Published review.");
        Ensure(!_round.GetMilestone(MilestoneType.PeerReview).IsPassed(now), "Review deadline passed.");
    }
}

public sealed class ReviewEvaluation : Entity
{
    public const int MaxPartLength = 4000;

    private ReviewEvaluation() { }

    internal ReviewEvaluation(string? strengths, string? weaknesses, string? questions) =>
        Update(strengths, weaknesses, questions);

    public string? Strengths { get; private set; }
    public string? Weaknesses { get; private set; }
    public string? Questions { get; private set; }
    public DateTimeOffset? PublishedAt { get; private set; }
    public bool IsPublished => PublishedAt.HasValue;
    public bool IsComplete => Strengths is not null && Weaknesses is not null && Questions is not null;

    // Kiểm tra hết rồi mới ghi, để lỗi không làm đổi nửa chừng nội dung nháp.
    internal void Update(string? strengths, string? weaknesses, string? questions)
    {
        var parts = new[] { Clean(strengths), Clean(weaknesses), Clean(questions) };
        if (parts.All(p => p is null)) throw new ArgumentException("Value required.");
        (Strengths, Weaknesses, Questions) = (parts[0], parts[1], parts[2]);
    }

    internal void Publish(DateTimeOffset now)
    {
        Ensure(!IsPublished, "Already published.");
        Ensure(IsComplete, "Evaluation incomplete.");
        PublishedAt = now;
    }

    private static string? Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        if (trimmed.Length > MaxPartLength) throw new ArgumentException("Review too long.");
        return trimmed;
    }
}