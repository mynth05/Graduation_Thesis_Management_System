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

    public void Evaluate(string content, DateTimeOffset now)
    {
        _round.RequireOpen(now);
        Reviewer.RequireActive();
        Ensure(now >= (EvaluatedAt ?? AssignedAt), "Backdated review.");
        Ensure(Evaluation?.IsPublished != true, "Published review.");
        Evaluation = new ReviewEvaluation(content);
        EvaluatedAt = now;
    }

    public void Publish(DateTimeOffset now)
    {
        _round.RequireOpen(now);
        Reviewer.RequireActive();
        Ensure(now >= (EvaluatedAt ?? AssignedAt), "Backdated review.");
        (Evaluation ?? throw new InvalidOperationException("Evaluation required.")).Publish(now);
    }
}

public sealed class ReviewEvaluation : Entity
{
    internal ReviewEvaluation(string content) => Content = Required(content);
    public string Content { get; private set; } = null!;
    public DateTimeOffset? PublishedAt { get; private set; }
    public bool IsPublished => PublishedAt.HasValue;

    internal void Publish(DateTimeOffset now)
    {
        Ensure(!IsPublished, "Already published.");
        PublishedAt = now;
    }
}
