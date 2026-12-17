namespace ThesisManagement.Domain.Entities;

public sealed record PublishedGrades(decimal Supervisor, decimal Reviewer, decimal Defense, decimal Total);

public sealed class Result : Entity
{
    private Result() { }

    private Thesis _thesis = null!;
    private readonly List<Score> _scores = [];
    private readonly List<AuditLog> _history = [];
    private ScoreWeights? _weights;

    internal Result(Thesis thesis) => _thesis = thesis;

    public DateTimeOffset? PublishedAt { get; private set; }
    public bool IsPublished => PublishedAt.HasValue;

    public void Record(Score score, DateTimeOffset now)
    {
        _thesis.Round.RequireOpen(now);
        score.Examiner.RequireActive();
        Ensure(!IsPublished && now >= _thesis.EligibleAt && _thesis.Status is (ThesisStatus.Eligible or ThesisStatus.UnderReview
            or ThesisStatus.Scheduled) && score.CanGrade(_thesis, now),
            "Score locked or unauthorized.");
        Ensure(!_scores.Any(s => s.Type == score.Type && s.Examiner.Id == score.Examiner.Id),
            "Duplicate score.");
        score.Attach(Id, now);
        _scores.Add(score);
    }

    public void Publish(Admin admin, ScoreWeights weights, DateTimeOffset now)
    {
        admin.RequireActive();
        _thesis.Round.RequireOpen(now);
        Ensure(!IsPublished && _thesis.Status == ThesisStatus.Scheduled &&
            _scores.OfType<SupervisorScore>().Any() &&
            _scores.OfType<ReviewerScore>().Any() &&
            _scores.OfType<DefenseScoreSheet>().Count() == 3,
            "Publication requires a complete unpublished result.");
        Ensure(_scores.All(s => s.RecordedAt <= now), "Backdated publication.");
        _weights = weights ?? throw new ArgumentNullException(nameof(weights));
        PublishedAt = now;
    }

    public PublishedGrades ReadPublished()
    {
        Ensure(IsPublished, "Unpublished result.");
        var weights = _weights ?? throw new InvalidOperationException("Unpublished result.");
        decimal Average(ScoreType type) =>
            Score.Round(_scores.Where(s => s.Type == type).Average(s => s.Value));

        var supervisor = Average(ScoreType.Supervisor);
        var reviewer = Average(ScoreType.Reviewer);
        var defense = Average(ScoreType.Defense);
        var total = supervisor * weights.Supervisor + reviewer * weights.Reviewer + defense * weights.Defense;
        return new PublishedGrades(supervisor, reviewer, defense, Score.Round(total));
    }

    public void Correct(Admin admin, ScoreType type, Guid examinerId, decimal value,
        string reason, DateTimeOffset now)
    {
        admin.RequireActive();
        _thesis.Round.RequireOpen(now);
        Ensure(IsPublished, "Published result required.");
        Ensure(now >= PublishedAt && !_history.Any(log => log.ChangedAt > now), "Backdated correction.");
        var original = _scores.SingleOrDefault(s => s.Type == type && s.Examiner.Id == examinerId)
            ?? throw new InvalidOperationException("Unknown score.");
        var corrected = Score.Normalize(value);
        var entry = new AuditLog(Id, admin.Id, type, examinerId, original.Value, corrected,
            Required(reason), now);
        _history.Add(entry);
        original.ApplyCorrection(corrected);
    }

    public IReadOnlyList<AuditLog> History(Admin admin)
    {
        admin.RequireActive();
        return _history.ToList().AsReadOnly();
    }
}
