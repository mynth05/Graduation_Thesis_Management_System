using ThesisManagement.Application.Grading;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using ThesisManagement.Domain.ValueObjects;

namespace ThesisManagement.UnitTests;

public sealed class GradingServiceTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static DateTimeOffset Day(int day) => Start.AddDays(day);
    private static readonly DateTimeOffset Slot = Day(4).AddHours(2);
    private static readonly DateTimeOffset ScoreDeadline = Day(4).AddHours(12);

    private static Milestone[] Dates() =>
    [
        new(MilestoneType.RegistrationStart, Start),
        new(MilestoneType.RegistrationEnd, Day(1)),
        new(MilestoneType.FirstProgress, Day(2)),
        new(MilestoneType.FirstComment, Day(2).AddHours(12)),
        new(MilestoneType.SecondProgress, Day(3)),
        new(MilestoneType.SecondComment, Day(3).AddHours(12)),
        new(MilestoneType.FinalReport, Day(4)),
        new(MilestoneType.PeerReview, Day(4).AddMinutes(30)),
        new(MilestoneType.Defense, Day(4).AddHours(6)),
        new(MilestoneType.ScoreEntry, ScoreDeadline),
        new(MilestoneType.Publication, Day(4).AddHours(18)),
        new(MilestoneType.RoundEnd, Day(5))
    ];

    private readonly Admin _admin = new("admin", "Admin");
    private readonly ThesisRound _round = new("Round", "2026-2027", Dates());
    private readonly Lecturer _supervisor, _reviewer, _secretary, _member, _other;
    private readonly Thesis _thesis;
    private readonly FakeRepository _repository;
    private readonly Clock _clock = new() { Now = Slot.AddHours(3) };

    public GradingServiceTests()
    {
        var department = new Department("IT");
        _supervisor = _admin.CreateLecturer("supervisor", "Supervisor", department);
        _reviewer = _admin.CreateLecturer("reviewer", "Reviewer", department);
        _secretary = _admin.CreateLecturer("secretary", "Secretary", department);
        _member = _admin.CreateLecturer("member", "Member", department);
        _other = _admin.CreateLecturer("other", "Other", department);
        var entry = _round.Enroll(_admin.CreateStudent("s", "Student", "01"), 8, Start);
        var quota = _round.SetQuota(_supervisor, 1, Start);
        _round.Open(Start);
        _thesis = entry.Register(quota, Start).Approve(Start);
        foreach (var stage in _thesis.Progress)
        {
            stage.CommentOnProgress("Đạt yêu cầu", stage.SubmissionDeadline.At);
            stage.PublishComment(stage.SubmissionDeadline.At);
        }
        _thesis.SubmitFinal("Đồ án", new FileRef("bao-cao.pdf", "application/pdf", 1024, "key"), Day(4).AddTicks(-1));
        _thesis.ConfirmEligibility(Day(4));
        var review = _thesis.AssignReviewer(_reviewer, Day(4).AddMinutes(10));
        review.Evaluate("Ưu điểm", "Hạn chế", "Câu hỏi", Day(4).AddMinutes(15));
        review.Publish(Day(4).AddMinutes(15));
        // Giảng viên phản biện làm chủ tịch hội đồng.
        _thesis.Schedule(new Committee(_round, Slot, Slot.AddHours(2),
        [
            new(_reviewer, CommitteeRole.Chair),
            new(_secretary, CommitteeRole.Secretary),
            new(_member, CommitteeRole.Member)
        ]), Day(4).AddMinutes(20));
        _repository = new FakeRepository(_thesis);
    }

    private GradingService ServiceFor(User actor, IDefenseScoreStrategy? strategy = null) =>
        new(_repository, new CurrentUser(actor), _clock, strategy ?? new AverageOfThreeSheets(), _repository);

    private Task<ScoreDto> Sheet(Lecturer lecturer, decimal value, GradingService? service = null) =>
        (service ?? ServiceFor(lecturer)).SaveAsync(_thesis.Id, ScoreType.Defense,
            new ScoreInput(value, "Trình bày rõ ràng"), CancellationToken.None);

    [Fact]
    public async Task RolesAreDetectedPerLecturer()
    {
        var reviewerView = Assert.Single(await ServiceFor(_reviewer).ListAsync(CancellationToken.None));
        Assert.Equal(new[] { ScoreType.Reviewer, ScoreType.Defense }, reviewerView.Scores.Select(s => s.Type));
        Assert.Equal(_thesis.Round.Id, reviewerView.RoundId);

        var supervisorView = Assert.Single(await ServiceFor(_supervisor).ListAsync(CancellationToken.None));
        Assert.Equal(ScoreType.Supervisor, Assert.Single(supervisorView.Scores).Type);

        Assert.Empty(await ServiceFor(_other).ListAsync(CancellationToken.None));
    }

    [Fact]
    public async Task ScoreIsRoundedSavedAndJournaled()
    {
        var result = await ServiceFor(_supervisor).SaveAsync(_thesis.Id, ScoreType.Supervisor,
            new ScoreInput(8.55m, null), CancellationToken.None);

        Assert.Equal(8.6m, result.Value);
        Assert.IsType<SupervisorScore>(_thesis.Result.Find(ScoreType.Supervisor, _supervisor.Id));
        var entry = Assert.Single(_repository.Entries);
        Assert.Null(entry.Previous);
        Assert.Equal(8.6m, entry.Value);
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(10.5)]
    public async Task ScoreOutsideRangeIsRejected(double value)
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ServiceFor(_reviewer).SaveAsync(_thesis.Id,
            ScoreType.Reviewer, new ScoreInput((decimal)value, null), CancellationToken.None));
        Assert.Empty(_thesis.Result.Scores);
        Assert.Empty(_repository.Entries);
    }

    [Fact]
    public async Task LecturerCanReviseBeforeDeadlineAndRevisionIsLogged()
    {
        var service = ServiceFor(_supervisor);
        await service.SaveAsync(_thesis.Id, ScoreType.Supervisor, new ScoreInput(7, null), CancellationToken.None);
        _clock.Now = _clock.Now.AddMinutes(5);

        var result = await service.SaveAsync(_thesis.Id, ScoreType.Supervisor, new ScoreInput(8, null),
            CancellationToken.None);

        Assert.Equal(8m, result.Value);
        Assert.Single(_thesis.Result.Scores);
        Assert.Equal(7m, _repository.Entries[^1].Previous);
    }

    [Fact]
    public async Task DefenseSheetRequiresComment()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => ServiceFor(_member).SaveAsync(_thesis.Id,
            ScoreType.Defense, new ScoreInput(8, "  "), CancellationToken.None));
        Assert.Empty(_thesis.Result.Scores);
    }

    [Fact]
    public async Task CommitteeScoreIsAverageOnceThreeSheetsExist()
    {
        await Sheet(_reviewer, 6);
        var second = await Sheet(_secretary, 8);
        Assert.Null(second.CommitteeScore);

        var third = await Sheet(_member, 10);

        Assert.Equal(3, third.DefenseSheets);
        Assert.Equal(8.0m, third.CommitteeScore);
        Assert.Equal("Trình bày rõ ràng", third.Comment);
    }

    [Fact]
    public async Task DefenseStrategyCanBeSwapped()
    {
        var median = new MedianOfThreeSheets();
        await Sheet(_reviewer, 6, ServiceFor(_reviewer, median));
        await Sheet(_secretary, 7, ServiceFor(_secretary, median));

        var third = await Sheet(_member, 10, ServiceFor(_member, median));

        Assert.Equal(7m, third.CommitteeScore);
        Assert.Equal(7.7m, _thesis.Result.CommitteeScore(new AverageOfThreeSheets()));
    }

    [Fact]
    public async Task DefenseCannotBeGradedDuringSession()
    {
        _clock.Now = Slot.AddHours(1);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Sheet(_member, 8));
        Assert.Empty(_thesis.Result.Scores);
    }

    [Fact]
    public async Task ScoresLockAtScoreEntryDeadline()
    {
        var service = ServiceFor(_supervisor);
        await service.SaveAsync(_thesis.Id, ScoreType.Supervisor, new ScoreInput(7, null), CancellationToken.None);
        _clock.Now = ScoreDeadline;

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveAsync(_thesis.Id,
            ScoreType.Supervisor, new ScoreInput(9, null), CancellationToken.None));
        Assert.Equal("Score entry closed.", error.Message);
        Assert.Equal(7m, _thesis.Result.Find(ScoreType.Supervisor, _supervisor.Id)!.Value);
        await Assert.ThrowsAsync<InvalidOperationException>(() => ServiceFor(_reviewer).SaveAsync(_thesis.Id,
            ScoreType.Reviewer, new ScoreInput(9, null), CancellationToken.None));
    }

    [Fact]
    public async Task LecturerWithoutRoleCannotGrade()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(() => ServiceFor(_other).SaveAsync(_thesis.Id,
            ScoreType.Supervisor, new ScoreInput(9, null), CancellationToken.None));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => ServiceFor(_supervisor).SaveAsync(_thesis.Id,
            ScoreType.Defense, new ScoreInput(9, "Tốt"), CancellationToken.None));
        Assert.Empty(_thesis.Result.Scores);
    }

    [Fact]
    public async Task StudentCannotGrade()
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ServiceFor(_thesis.Student).SaveAsync(
            _thesis.Id, ScoreType.Supervisor, new ScoreInput(9, null), CancellationToken.None));
    }

    private sealed class CurrentUser(User user) : ICurrentUser
    {
        public User User { get; } = user;
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeRepository(Thesis thesis) : IGradingRepository, IGradingJournal
    {
        public List<ScoreEvent> Entries { get; } = [];
        public void AddEntry(ScoreEvent change) => Entries.Add(change);

        public Task<IReadOnlyList<GradingItem>> GradedByAsync(Guid lecturerId, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<GradingItem>>([new GradingItem(thesis, thesis.Result)]);

        public Task<T> ChangeAsync<T>(Guid thesisId, Func<Thesis, Result, T> change, CancellationToken token) =>
            thesisId == thesis.Id ? Task.FromResult(change(thesis, thesis.Result)) : throw new KeyNotFoundException();
    }
}