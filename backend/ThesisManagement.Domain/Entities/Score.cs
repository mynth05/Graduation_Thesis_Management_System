namespace ThesisManagement.Domain.Entities;

public abstract class Score : Entity
{
    private protected Score() { }

    private protected Score(Lecturer examiner, decimal value)
    {
        ArgumentNullException.ThrowIfNull(examiner);
        Examiner = examiner;
        Value = Normalize(value);
    }

    public Guid? ResultId { get; private set; }
    public DateTimeOffset? RecordedAt { get; private set; }

    internal void Attach(Guid resultId, DateTimeOffset now)
    {
        Ensure(ResultId is null, "Score already recorded.");
        ResultId = resultId;
        RecordedAt = now;
    }

    internal void ApplyCorrection(decimal value) => Value = Normalize(value);

    internal static decimal Normalize(decimal value)
    {
        if (value is < 0 or > 10) throw new ArgumentOutOfRangeException(nameof(value));
        return Round(value);
    }

    internal static decimal Round(decimal value) => decimal.Round(value, 1, MidpointRounding.AwayFromZero);
    public Lecturer Examiner { get; private set; } = null!;
    public decimal Value { get; private set; }
    public abstract ScoreType Type { get; }
    internal abstract bool CanGrade(Thesis thesis, DateTimeOffset now);
}

public sealed class SupervisorScore : Score
{
    private SupervisorScore() { }

    public SupervisorScore(Lecturer examiner, decimal value) : base(examiner, value) { }

    public override ScoreType Type => ScoreType.Supervisor;
    internal override bool CanGrade(Thesis thesis, DateTimeOffset now) => Examiner.Id == thesis.Supervisor.Id;
}

public sealed class ReviewerScore : Score
{
    private ReviewerScore() { }

    public ReviewerScore(Lecturer examiner, decimal value) : base(examiner, value) { }

    public override ScoreType Type => ScoreType.Reviewer;
    internal override bool CanGrade(Thesis thesis, DateTimeOffset now) =>
        thesis.Review is { } review && Examiner.Id == review.Reviewer.Id && now >= review.AssignedAt;
}

public sealed class DefenseScoreSheet : Score
{
    private DefenseScoreSheet() { }

    public DefenseScoreSheet(Lecturer examiner, decimal value) : base(examiner, value) { }

    public override ScoreType Type => ScoreType.Defense;
    internal override bool CanGrade(Thesis thesis, DateTimeOffset now) =>
        thesis.Committee is { } panel && panel.Contains(Examiner) && now >= panel.Start;
}
