using ThesisManagement.Application.Results;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using ThesisManagement.Domain.ValueObjects;

namespace ThesisManagement.UnitTests;

public sealed class ResultServiceTests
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
    private readonly Lecturer _supervisor, _reviewer, _chair, _secretary, _member;
    private readonly Thesis _complete, _incomplete;
    private readonly FakeRepository _repository;
    private readonly Clock _clock = new() { Now = ScoreDeadline.AddHours(1) };

    public ResultServiceTests()
    {
        var department = new Department("IT");
        _supervisor = _admin.CreateLecturer("supervisor", "Supervisor", department);
        _reviewer = _admin.CreateLecturer("reviewer", "Reviewer", department);
        _chair = _admin.CreateLecturer("chair", "Chair", department);
        _secretary = _admin.CreateLecturer("secretary", "Secretary", department);
        _member = _admin.CreateLecturer("member", "Member", department);
        StudentRound[] entries =
        [
            _round.Enroll(_admin.CreateStudent("s1", "Student 1", "01"), 8, Start),
            _round.Enroll(_admin.CreateStudent("s2", "Student 2", "02"), 8, Start)
        ];
        var quota = _round.SetQuota(_supervisor, 2, Start);
        _round.Open(Start);
        var panel = new Committee(_round, Slot, Slot.AddHours(2),
        [
            new(_chair, CommitteeRole.Chair), new(_secretary, CommitteeRole.Secretary), new(_member, CommitteeRole.Member)
        ]);
        _complete = Prepare(entries[0], quota, panel);
        _incomplete = Prepare(entries[1], quota, panel);

        var graded = Slot.AddHours(3);
        _complete.Result.Record(new SupervisorScore(_supervisor, 9), graded);
        _complete.Result.Record(new ReviewerScore(_reviewer, 7), graded);
        _complete.Result.Record(new DefenseScoreSheet(_chair, 6, "Ổn"), graded);
        _complete.Result.Record(new DefenseScoreSheet(_secretary, 8, "Tốt"), graded);
        _complete.Result.Record(new DefenseScoreSheet(_member, 10, "Rất tốt"), graded);
        _incomplete.Result.Record(new SupervisorScore(_supervisor, 8), graded);
        _incomplete.Result.Record(new ReviewerScore(_reviewer, 8), graded);
        _incomplete.Result.Record(new DefenseScoreSheet(_chair, 7, "Ổn"), graded);
        _incomplete.Result.Record(new DefenseScoreSheet(_secretary, 7, "Ổn"), graded);
        _repository = new FakeRepository([_complete, _incomplete]);
    }

    private Thesis Prepare(StudentRound entry, SupervisionQuota quota, Committee panel)
    {
        var thesis = entry.Register(quota, Start).Approve(Start);
        foreach (var stage in thesis.Progress)
        {
            stage.CommentOnProgress("Đạt yêu cầu", stage.SubmissionDeadline.At);
            stage.PublishComment(stage.SubmissionDeadline.At);
        }
        thesis.SubmitFinal("Đồ án", new FileRef("bao-cao.pdf", "application/pdf", 1024, "key"), Day(4).AddTicks(-1));
        thesis.ConfirmEligibility(Day(4));
        var review = thesis.AssignReviewer(_reviewer, Day(4).AddMinutes(10));
        review.Evaluate("Ưu điểm", "Hạn chế", "Câu hỏi", Day(4).AddMinutes(15));
        review.Publish(Day(4).AddMinutes(15));
        thesis.Schedule(panel, Day(4).AddMinutes(20));
        return thesis;
    }

    private ResultService ServiceFor(User actor, ScoreWeights? weights = null) =>
        new(_repository, new CurrentUser(actor), _clock, weights ?? new ScoreWeights(0.2m, 0.3m, 0.5m),
            new AverageOfThreeSheets(), _repository);

    [Fact]
    public async Task BoardShowsPreviewTotalsAndMissingScores()
    {
        var board = await ServiceFor(_admin).BoardAsync(_round.Id, null, CancellationToken.None);

        var complete = board.Single(r => r.ThesisId == _complete.Id);
        Assert.Equal(7.9m, complete.Total);
        Assert.Equal(8.0m, complete.Defense);
        Assert.False(complete.Published);
        Assert.Empty(complete.Missing);

        var incomplete = board.Single(r => r.ThesisId == _incomplete.Id);
        Assert.Null(incomplete.Total);
        var missing = Assert.Single(incomplete.Missing);
        Assert.Equal(ScoreType.Defense, missing.Type);
        Assert.Equal(_member.Id, missing.ExaminerId);
    }

    [Fact]
    public async Task PublishLocksCompleteResultsAndSkipsIncomplete()
    {
        var board = await ServiceFor(_admin).PublishAsync(_round.Id, null, CancellationToken.None);

        Assert.True(board.Single(r => r.ThesisId == _complete.Id).Published);
        Assert.False(board.Single(r => r.ThesisId == _incomplete.Id).Published);
        Assert.Equal(ThesisStatus.Published, _complete.Status);
        Assert.Equal(ThesisStatus.Scheduled, _incomplete.Status);
        var entry = Assert.Single(_repository.Entries);
        Assert.Equal(ResultAction.Published, entry.Action);
        Assert.Equal(7.9m, entry.Total);
        Assert.Equal(_complete.Student.Id, Assert.Single(_repository.Alerts).RecipientId);
    }

    [Fact]
    public async Task PublishBeforeScoreEntryDeadlineIsRejected()
    {
        _clock.Now = ScoreDeadline.AddMinutes(-1);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ServiceFor(_admin).PublishAsync(_round.Id, null, CancellationToken.None));
        Assert.False(_complete.Result.IsPublished);
        Assert.Empty(_repository.Alerts);
    }

    [Fact]
    public async Task TotalUsesConfiguredWeights()
    {
        var board = await ServiceFor(_admin, new ScoreWeights(0.5m, 0.25m, 0.25m))
            .BoardAsync(_round.Id, null, CancellationToken.None);

        Assert.Equal(8.3m, board.Single(r => r.ThesisId == _complete.Id).Total);
    }

    [Fact]
    public async Task StudentSeesOnlyOwnPublishedResult()
    {
        await ServiceFor(_admin).PublishAsync(_round.Id, null, CancellationToken.None);

        var mine = Assert.Single(await ServiceFor(_complete.Student).MineAsync(CancellationToken.None));
        Assert.Equal(7.9m, mine.Total);
        Assert.Empty(await ServiceFor(_incomplete.Student).MineAsync(CancellationToken.None));
    }

    [Fact]
    public async Task CorrectionRecalculatesTotalAndIsLogged()
    {
        var service = ServiceFor(_admin);
        await service.PublishAsync(_round.Id, null, CancellationToken.None);
        _clock.Now = _clock.Now.AddMinutes(10);

        var row = await service.CorrectAsync(_round.Id, _complete.Id,
            new CorrectionInput(ScoreType.Supervisor, _supervisor.Id, 10, "Nhập nhầm"), CancellationToken.None);

        Assert.Equal(8.1m, row.Total);
        Assert.Equal(9m, Assert.Single(_complete.Result.History(_admin)).PreviousValue);
        var entry = _repository.Entries[^1];
        Assert.Equal(ResultAction.Corrected, entry.Action);
        Assert.Equal(7.9m, entry.PreviousTotal);
        Assert.Equal(2, _repository.Alerts.Count);
    }

    [Fact]
    public async Task CorrectionRequiresReason()
    {
        var service = ServiceFor(_admin);
        await service.PublishAsync(_round.Id, null, CancellationToken.None);

        await Assert.ThrowsAsync<ArgumentException>(() => service.CorrectAsync(_round.Id, _complete.Id,
            new CorrectionInput(ScoreType.Supervisor, _supervisor.Id, 10, " "), CancellationToken.None));
        Assert.Empty(_complete.Result.History(_admin));
    }

    [Fact]
    public async Task UnpublishedResultCannotBeCorrected()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => ServiceFor(_admin).CorrectAsync(_round.Id,
            _incomplete.Id, new CorrectionInput(ScoreType.Supervisor, _supervisor.Id, 9, "Sửa"),
            CancellationToken.None));
    }

    [Fact]
    public async Task ReopenedScoreEntryAcceptsMissingScoreAfterRoundEnd()
    {
        _clock.Now = Day(5);
        var until = Day(6);
        Assert.Throws<InvalidOperationException>(() =>
            _incomplete.Result.Record(new DefenseScoreSheet(_member, 7, "Ổn"), Day(5)));

        await ServiceFor(_admin).ReopenAsync(_round.Id, new ReopenInput(until, "Ủy viên ốm"), default);
        Assert.Contains("Ủy viên ốm", Assert.Single(_repository.RoundEntries).Detail);
        Assert.Equal(_member.Id, Assert.Single(_repository.Alerts).RecipientId);
        _incomplete.Result.Record(new DefenseScoreSheet(_member, 7, "Ổn"), Day(5));

        // Chức năng khác vẫn khóa; chưa hết hạn mới thì chưa công bố, hết hạn mới thì khóa nhập điểm.
        Assert.Throws<InvalidOperationException>(() => _round.SetQuota(_supervisor, 9, Day(5)));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ServiceFor(_admin).PublishAsync(_round.Id, null, default));
        _clock.Now = until;
        Assert.Throws<InvalidOperationException>(() =>
            _incomplete.Result.Revise(_member, ScoreType.Defense, 8, "Sửa", until));
        await ServiceFor(_admin).PublishAsync(_round.Id, null, default);
        Assert.True(_incomplete.Result.IsPublished);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ServiceFor(_admin).ReopenAsync(_round.Id, new ReopenInput(Day(7), "Lý do"), default));
    }

    [Fact]
    public async Task ReopeningNeedsPassedDeadlineFutureDateAndReason()
    {
        var service = ServiceFor(_admin);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.ReopenAsync(_round.Id, new ReopenInput(Day(6), " "), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.ReopenAsync(_round.Id, new ReopenInput(_clock.Now, "Lý do"), default));
        _clock.Now = ScoreDeadline.AddMinutes(-1);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ReopenAsync(_round.Id, new ReopenInput(Day(6), "Lý do"), default));
        Assert.Null(_round.ScoreEntryReopenedUntil);
        Assert.Empty(_repository.RoundEntries);
    }

    [Fact]
    public async Task ReopeningRequiresManagingWholeRound()
    {
        _repository.ManagesRound = false;

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            ServiceFor(_admin).ReopenAsync(_round.Id, new ReopenInput(Day(6), "Lý do"), default));
        Assert.Null(_round.ScoreEntryReopenedUntil);
        Assert.Empty(_repository.RoundEntries);
        Assert.Empty(_repository.Alerts);
    }

    [Fact]
    public async Task OnlyAdminCanPublish()
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            ServiceFor(_chair).ReopenAsync(_round.Id, new ReopenInput(Day(6), "Lý do"), default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            ServiceFor(_chair).PublishAsync(_round.Id, null, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            ServiceFor(_admin).MineAsync(CancellationToken.None));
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

    private sealed class FakeRepository(IReadOnlyList<Thesis> theses) : IResultRepository, IResultJournal
    {
        public List<ResultEvent> Entries { get; } = [];
        public List<Notification> Alerts { get; } = [];
        public void AddNotification(Notification notification) => Alerts.Add(notification);
        public void AddEntry(ResultEvent change) => Entries.Add(change);
        public List<RoundChange> RoundEntries { get; } = [];
        public void AddEntry(RoundChange change) => RoundEntries.Add(change);

        private IReadOnlyList<ResultItem> Items => theses.Select(t => new ResultItem(t, t.Result)).ToList();

        public Task<IReadOnlyList<ResultItem>> RoundAsync(Guid roundId, Guid adminId, Guid? committeeId,
            CancellationToken token) => Task.FromResult(Items);

        public Task<T> ChangeAsync<T>(Guid roundId, Guid adminId, Guid? committeeId,
            Func<IReadOnlyList<ResultItem>, T> change, CancellationToken token) => Task.FromResult(change(Items));

        public Task<IReadOnlyList<ResultItem>> PublishedForStudentAsync(Guid studentId, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<ResultItem>>(Items.Where(i => i.Thesis.Student.Id == studentId).ToList());
        public bool ManagesRound { get; set; } = true;
        public Task<bool> ManagesRoundAsync(Guid roundId, Guid adminId, CancellationToken token) =>
            Task.FromResult(ManagesRound);
    }
}