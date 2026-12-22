namespace ThesisManagement.Domain.Entities;

public sealed record PublishedGrades(decimal Supervisor, decimal Reviewer, decimal Defense, decimal Total);
// UC15 P1: điểm thành phần còn thiếu và giảng viên phải nhập.
public sealed record PendingScore(ScoreType Type, Lecturer Examiner);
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
    public IReadOnlyList<Score> Scores => _scores.AsReadOnly();

    public Score? Find(ScoreType type, Guid examinerId) =>
        _scores.SingleOrDefault(s => s.Type == type && s.Examiner.Id == examinerId);

    public void Record(Score score, DateTimeOffset now)
    {
        _thesis.Round.RequireOpen(now);
        RequireEntryOpen(now);
        score.Examiner.RequireActive();
        Ensure(!IsPublished && now >= _thesis.EligibleAt && _thesis.Status is (ThesisStatus.Eligible or ThesisStatus.UnderReview
            or ThesisStatus.Scheduled) && score.CanGrade(_thesis, now),
            "Score locked or unauthorized.");
        Ensure(!_scores.Any(s => s.Type == score.Type && s.Examiner.Id == score.Examiner.Id),
            "Duplicate score.");
        score.Attach(Id, now);
        _scores.Add(score);
    }

    // UC14 O2: giảng viên sửa điểm của chính mình trước hạn nhập điểm và trước khi công bố. Trả về điểm cũ.
    public decimal Revise(Lecturer examiner, ScoreType type, decimal value, string? comment, DateTimeOffset now)
    {
        _thesis.Round.RequireOpen(now);
        RequireEntryOpen(now);
        examiner.RequireActive();
        var score = Find(type, examiner.Id) ?? throw new InvalidOperationException("Unknown score.");
        Ensure(!IsPublished && now >= score.RecordedAt && score.CanGrade(_thesis, now),
            "Score locked or unauthorized.");
        var previous = score.Value;
        var corrected = Score.Normalize(value);
        if (score is DefenseScoreSheet sheet) sheet.Remark(comment);
        score.ApplyCorrection(corrected);
        return previous;
    }

    // UC14 hậu điều kiện (2): điểm hội đồng tính theo chiến lược được chọn; null khi chưa đủ phiếu.
    public decimal? CommitteeScore(IDefenseScoreStrategy strategy)
    {
        ArgumentNullException.ThrowIfNull(strategy);
        return strategy.Combine(_scores.OfType<DefenseScoreSheet>().ToList());
    }

    // Tiền điều kiện (3), O3: hết hạn nhập điểm hoặc đã công bố thì khóa.
    private void RequireEntryOpen(DateTimeOffset now) =>
        Ensure(!IsPublished && !_thesis.Round.GetMilestone(MilestoneType.ScoreEntry).IsPassed(now),
            "Score entry closed.");

    // UC15 bước 4–5: công bố và khóa. Tiền điều kiện: buổi bảo vệ đã kết thúc và đã qua hạn nhập điểm.
    public void Publish(Admin admin, ScoreWeights weights, DateTimeOffset now)
    {
        admin.RequireActive();
        _thesis.Round.RequireNotArchived();
        Ensure(now >= _thesis.Round.Date(MilestoneType.ScoreEntry) &&
            _thesis.Committee is { } panel && now >= panel.End, "Publication too early.");
        Ensure(!IsPublished && _thesis.Status == ThesisStatus.Scheduled &&
            _scores.OfType<SupervisorScore>().Any() &&
            _scores.OfType<ReviewerScore>().Any() &&
            _scores.OfType<DefenseScoreSheet>().Count() == 3,
            "Publication requires a complete unpublished result.");
        Ensure(_scores.All(s => s.RecordedAt <= now), "Backdated publication.");
        _weights = weights ?? throw new ArgumentNullException(nameof(weights));
        PublishedAt = now;
        _thesis.MarkPublished();
    }

    // Hậu điều kiện (2): điểm đã công bố, tính theo trọng số đã khóa lúc công bố.
    public PublishedGrades ReadPublished(IDefenseScoreStrategy? strategy = null)
    {
        Ensure(IsPublished, "Unpublished result.");
        var weights = _weights ?? throw new InvalidOperationException("Unpublished result.");
        return Compute(weights, strategy ?? new AverageOfThreeSheets());
    }

    // UC15 bước 3–4: bảng điểm tạm tính cho quản trị xem trước khi công bố; cần đủ điểm.
    public PublishedGrades Preview(ScoreWeights weights, IDefenseScoreStrategy strategy)
    {
        ArgumentNullException.ThrowIfNull(weights);
        ArgumentNullException.ThrowIfNull(strategy);
        Ensure(MissingScores().Count == 0, "Incomplete scores.");
        return Compute(weights, strategy);
    }

    // UC15 bước 2, P1: liệt kê điểm thành phần còn thiếu và giảng viên chưa nhập.
    public IReadOnlyList<PendingScore> MissingScores()
    {
        var pending = new List<PendingScore>();
        if (Find(ScoreType.Supervisor, _thesis.Supervisor.Id) is null)
            pending.Add(new PendingScore(ScoreType.Supervisor, _thesis.Supervisor));
        if (_thesis.Review is { } review && Find(ScoreType.Reviewer, review.Reviewer.Id) is null)
            pending.Add(new PendingScore(ScoreType.Reviewer, review.Reviewer));
        if (_thesis.Committee is { } panel)
            pending.AddRange(panel.Members.Where(m => Find(ScoreType.Defense, m.Lecturer.Id) is null)
                .Select(m => new PendingScore(ScoreType.Defense, m.Lecturer)));
        return pending;
    }

    // Bước 3: điểm tổng hợp theo trọng số, làm tròn đến 0,1; điểm hội đồng tính bằng Strategy của UC14.
    private PublishedGrades Compute(ScoreWeights weights, IDefenseScoreStrategy strategy)
    {
        decimal Average(ScoreType type) =>
            Score.Round(_scores.Where(s => s.Type == type).Average(s => s.Value));

        var supervisor = Average(ScoreType.Supervisor);
        var reviewer = Average(ScoreType.Reviewer);
        var defense = strategy.Combine(_scores.OfType<DefenseScoreSheet>().ToList())
            ?? throw new InvalidOperationException("Incomplete scores.");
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