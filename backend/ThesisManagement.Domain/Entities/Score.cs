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

    // UC14 bước 3, O1: thang 0–10, làm tròn đến 0,1.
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
    public const int MaxCommentLength = 2000;

    private DefenseScoreSheet() { }

    public DefenseScoreSheet(Lecturer examiner, decimal value) : base(examiner, value) { }

    // UC14 bước 2: phiếu điểm bảo vệ kèm nhận xét.
    public DefenseScoreSheet(Lecturer examiner, decimal value, string comment) : base(examiner, value) =>
        Comment = Checked(comment);

    public string? Comment { get; private set; }
    public override ScoreType Type => ScoreType.Defense;

    // Tiền điều kiện (2): chỉ chấm khi buổi bảo vệ đã diễn ra xong.
    internal override bool CanGrade(Thesis thesis, DateTimeOffset now) =>
        thesis.Committee is { } panel && panel.Contains(Examiner) && now >= panel.End;

    internal void Remark(string? comment) => Comment = Checked(comment);

    private static string Checked(string? comment)
    {
        var text = Required(comment ?? "");
        if (text.Length > MaxCommentLength) throw new ArgumentException("Comment too long.");
        return text;
    }
}