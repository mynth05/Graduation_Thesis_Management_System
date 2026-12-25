using System.Text;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Application.Statistics;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using ThesisManagement.Domain.ValueObjects;

namespace ThesisManagement.UnitTests;

public sealed class StatisticsServiceTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static DateTimeOffset Day(int day) => Start.AddDays(day);
    private static readonly DateTimeOffset Slot = Day(4).AddHours(2);
    private static readonly DateTimeOffset Scored = Day(4).AddHours(13);
    private static readonly DateTimeOffset Finished = Day(4).AddHours(19);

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
        new(MilestoneType.ScoreEntry, Day(4).AddHours(12)),
        new(MilestoneType.Publication, Day(4).AddHours(18)),
        new(MilestoneType.RoundEnd, Day(5))
    ];

    private readonly Admin _admin = new("admin", "Admin");
    private readonly ThesisRound _round = new("Đợt 1", "2026-2027", Dates());
    private readonly Lecturer _supervisor, _reviewer;
    private readonly Lecturer[] _panel;
    private readonly Thesis _defended, _refused;
    private readonly FakeStore _store;
    private readonly Clock _clock = new() { Now = Finished };

    // Ba sinh viên: một người bảo vệ, một người bị từ chối bảo vệ, một người thừa tín chỉ nên không có đồ án.
    public StatisticsServiceTests()
    {
        var department = new Department("IT");
        Lecturer Create(string name) => _admin.CreateLecturer(name, name, department);
        _supervisor = Create("supervisor");
        _reviewer = Create("reviewer");
        _panel = [Create("chair"), Create("secretary"), Create("member")];
        var first = _round.Enroll(_admin.CreateStudent("s1", "Student 1", "01"), 8, Start);
        var second = _round.Enroll(_admin.CreateStudent("s2", "Student 2", "02"), 8, Start);
        _round.Enroll(_admin.CreateStudent("s3", "Student 3", "03"), 20, Start);
        var quota = _round.SetQuota(_supervisor, 5, Start);
        _round.Open(Start);
        _defended = Submit(first, quota);
        _refused = Submit(second, quota);
        _refused.RejectEligibility("Chưa đạt", Day(4));

        _defended.ConfirmEligibility(Day(4));
        var review = _defended.AssignReviewer(_reviewer, Day(4).AddMinutes(10));
        review.Evaluate("Ưu điểm", "Hạn chế", "Câu hỏi", Day(4).AddMinutes(15));
        review.Publish(Day(4).AddMinutes(15));
        _defended.Schedule(new Committee(_round, Slot, Slot.AddHours(2),
        [
            new(_panel[0], CommitteeRole.Chair), new(_panel[1], CommitteeRole.Secretary),
            new(_panel[2], CommitteeRole.Member)
        ]), Day(4).AddMinutes(20));
        var graded = Slot.AddHours(3);
        _defended.Result.Record(new SupervisorScore(_supervisor, 8), graded);
        _defended.Result.Record(new ReviewerScore(_reviewer, 8), graded);
        foreach (var member in _panel) _defended.Result.Record(new DefenseScoreSheet(member, 8, "Tốt"), graded);
        _store = new FakeStore(_round);
    }

    private static Thesis Submit(StudentRound entry, SupervisionQuota quota)
    {
        var thesis = entry.Register(quota, Start).Approve(Start);
        foreach (var stage in thesis.Progress)
        {
            stage.CommentOnProgress("Đạt yêu cầu", stage.SubmissionDeadline.At);
            stage.PublishComment(stage.SubmissionDeadline.At);
        }
        thesis.SubmitFinal("Đồ án", new FileRef("bao-cao.pdf", "application/pdf", 1024, "key"), Day(4).AddTicks(-1));
        return thesis;
    }

    private void Publish() => _defended.Result.Publish(_admin, new ScoreWeights(0.2m, 0.3m, 0.5m), Scored);

    private StatisticsService Service(User? user = null, IStatisticsStore? store = null) =>
        new(store ?? _store, new Current(user ?? _admin), _clock, new AverageOfThreeSheets());

    [Fact]
    public async Task CountsStudentsSubmissionsAndLecturers()
    {
        var data = await Service().GetAsync(_round.Id, default);
        Assert.Equal((3, 2, 2), (data.Students, data.Eligible, data.Supervised));
        Assert.Equal((2, 1, 1, 0), (data.FinalSubmitted, data.DefenseEligible, data.Refused, data.Published));
        Assert.All(data.Stages, s => Assert.Equal((0, 2, 0), (s.Submitted, s.NotSubmitted, s.LateComments)));
        Assert.Equal(new LecturerStatistics("supervisor", 2, 5), Assert.Single(data.Lecturers));
    }

    [Fact]
    public async Task RefusedThesisCountsAsZero()
    {
        Publish();
        var data = await Service().GetAsync(_round.Id, default);
        Assert.Equal([1, 0, 0, 1, 0], data.Scores.Select(b => b.Count));
        Assert.Equal(4m, data.AverageScore);
    }

    [Fact]
    public async Task EmptyRoundShowsZeros()
    {
        var empty = new ThesisRound("Trống", "2026-2027", Dates());
        var data = await Service(store: new FakeStore(empty)).GetAsync(empty.Id, default);
        Assert.Equal((0, 0, 0, 0m), (data.Students, data.Supervised, data.Published, data.AverageScore));
        Assert.All(data.Scores, b => Assert.Equal(0, b.Count));
    }

    [Fact]
    public async Task OverdueCommentsAreCounted()
    {
        var round = new ThesisRound("Đợt 2", "2026-2027", Dates());
        var entry = round.Enroll(_admin.CreateStudent("s4", "Student 4", "04"), 8, Start);
        var quota = round.SetQuota(_supervisor, 1, Start);
        round.Open(Start);
        entry.Register(quota, Start).Approve(Start);
        _clock.Now = Day(3);
        var data = await Service(store: new FakeStore(round)).GetAsync(round.Id, default);
        Assert.Equal([1, 0], data.Stages.Select(s => s.LateComments));
    }

    [Fact]
    public async Task ArchiveIsBlockedWhileResultIsPending()
    {
        var error = await Assert.ThrowsAsync<ArchiveException>(() => Service().ArchiveAsync(_round.Id, default));
        Assert.Contains("01", error.Message);
        Assert.DoesNotContain("02", error.Message);
        Assert.Null(_round.ArchivedAt);
        Assert.Empty(_store.Journal);
    }

    [Fact]
    public async Task ArchiveMakesRoundReadOnly()
    {
        Publish();
        var data = await Service().ArchiveAsync(_round.Id, default);
        Assert.Equal(Finished, data.ArchivedAt);
        Assert.Equal(RoundAction.Archived, Assert.Single(_store.Journal).Action);
        Assert.Equal(RoundStatus.Ended, _round.StatusAt(Finished));

        Assert.Throws<InvalidOperationException>(() => _defended.Chat.Send(_supervisor, "Chào em", Finished));
        Assert.Throws<InvalidOperationException>(() => _defended.Result.Correct(_admin, ScoreType.Supervisor,
            _supervisor.Id, 9, "Sửa", Finished));
        Assert.Throws<InvalidOperationException>(() => _round.SetQuota(_supervisor, 9, Finished));
        // Vẫn đọc được.
        Assert.Empty(_defended.Chat.Read(_supervisor));
        Assert.Equal(8m, _defended.Result.ReadPublished().Total);
    }

    [Fact]
    public async Task ArchiveNeedsFinishedRoundAndHappensOnce()
    {
        Publish();
        _clock.Now = Finished.AddHours(-2);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Service().ArchiveAsync(_round.Id, default));
        _clock.Now = Finished;
        await Service().ArchiveAsync(_round.Id, default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Service().ArchiveAsync(_round.Id, default));
    }

    // Quên công bố trước RoundEnd: vẫn công bố rồi lưu trữ được, giữ điểm thật.
    [Fact]
    public async Task CompleteResultCanBePublishedAtRoundEndThenArchived()
    {
        _clock.Now = Day(5);
        await Assert.ThrowsAsync<ArchiveException>(() => Service().ArchiveAsync(_round.Id, default));
        _defended.Result.Publish(_admin, new ScoreWeights(0.2m, 0.3m, 0.5m), Day(5));
        Assert.Equal(Day(5), (await Service().ArchiveAsync(_round.Id, default)).ArchivedAt);
        Assert.Equal(8m, _defended.Result.ReadPublished().Total);
    }

    [Fact]
    public async Task UnfinishedThesisIsClosedWithReasonAndCountsAsZero()
    {
        var round = new ThesisRound("Đợt 3", "2026-2027", Dates());
        var entry = round.Enroll(_admin.CreateStudent("s5", "Student 5", "05"), 8, Start);
        var quota = round.SetQuota(_supervisor, 1, Start);
        round.Open(Start);
        var thesis = entry.Register(quota, Start).Approve(Start);
        var store = new FakeStore(round);
        _clock.Now = Day(4);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Service(store: store).CloseThesisAsync(round.Id, thesis.Id, "Không nộp", default));

        _clock.Now = Day(5);
        var data = await Service(store: store).CloseThesisAsync(round.Id, thesis.Id, "Không nộp", default);
        Assert.Equal((1, 0m), (data.Refused, data.AverageScore));
        Assert.Equal(1, data.Scores[0].Count);
        Assert.Equal(RoundAction.ThesisClosed, Assert.Single(store.Journal).Action);
        Assert.Equal(thesis.Student.Id, Assert.Single(store.Notices).RecipientId);
        Assert.NotNull((await Service(store: store).ArchiveAsync(round.Id, default)).ArchivedAt);
    }

    [Fact]
    public async Task DefendedThesisCannotBeClosed() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Service().CloseThesisAsync(_round.Id, _defended.Id, "Lý do", default));

    [Fact]
    public async Task ExportEscapesCells()
    {
        var round = new ThesisRound("=1+1, \"thử\"", "2026-2027", Dates());
        var bytes = await Service(store: new FakeStore(round)).ExportAsync(round.Id, default);
        Assert.Equal(Encoding.UTF8.GetPreamble(), bytes[..3]);
        Assert.StartsWith("Đợt,\"'=1+1, \"\"thử\"\"\"\r\n", Encoding.UTF8.GetString(bytes[3..]));
    }

    [Fact]
    public async Task OnlyAdminCanUseStatistics()
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service(_supervisor).GetAsync(_round.Id, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            Service(_supervisor).ArchiveAsync(_round.Id, default));
    }

    private sealed record Current(User User) : ICurrentUser;

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeStore(ThesisRound round) : IStatisticsStore
    {
        public List<RoundChange> Journal { get; } = [];
        public List<Notification> Notices { get; } = [];

        private RoundData Data => new(round, round.Theses.ToDictionary(t => t.Id, t => t.Result));

        public Task<RoundData> LoadAsync(Guid roundId, CancellationToken token) => Task.FromResult(Data);

        public Task<T> ChangeAsync<T>(Guid roundId, Func<RoundData, (T Value, RoundChange Entry,
            Notification? Notice)> change, CancellationToken token)
        {
            var (value, entry, notice) = change(Data);
            Journal.Add(entry);
            if (notice is not null) Notices.Add(notice);
            return Task.FromResult(value);
        }
    }
}