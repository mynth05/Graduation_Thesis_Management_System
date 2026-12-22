using ThesisManagement.Application.Defense;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using ThesisManagement.Domain.ValueObjects;

namespace ThesisManagement.UnitTests;

public sealed class DefenseEligibilityServiceTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static DateTimeOffset Day(int day) => Start.AddDays(day);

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
    private readonly ThesisRound _round = new("Round", "2026-2027", Dates());
    private readonly Lecturer _supervisor;
    private readonly Lecturer _otherLecturer;
    private readonly Thesis _thesis;
    private readonly Journal _journal = new();
    private readonly FakeRepository _repository;

    public DefenseEligibilityServiceTests()
    {
        var department = new Department("IT");
        _supervisor = _admin.CreateLecturer("supervisor", "Supervisor", department);
        _otherLecturer = _admin.CreateLecturer("other", "Other", department);
        var entry = _round.Enroll(_admin.CreateStudent("s", "Student", "01"), 8, Start);
        var quota = _round.SetQuota(_supervisor, 1, Start);
        _round.Open(Start);
        _thesis = entry.Register(quota, Start).Approve(Start);
        foreach (var stage in _thesis.Progress)
        {
            stage.CommentOnProgress("Đạt yêu cầu", stage.SubmissionDeadline.At);
            stage.PublishComment(stage.SubmissionDeadline.At);
        }
        _thesis.SubmitFinal("Quản lý đồ án", new FileRef("bao-cao.pdf", "application/pdf", 1024, "key"),
            Day(4).AddTicks(-1));
        _repository = new FakeRepository(_thesis, _admin.Id);
    }

    private DefenseEligibilityService ServiceFor(User actor) =>
        new(_repository, new CurrentUser(actor), new FixedClock(Day(4)),
            new DefensePublisher([new DefenseAudit(_journal), new DefenseAlerts(_journal)]));

    [Fact]
    public async Task SupervisorApprovesAndStudentAndAdminAreNotified()
    {
        var result = await ServiceFor(_supervisor).ApproveAsync(_thesis.Id, 1, CancellationToken.None);

        Assert.Equal(ThesisStatus.Eligible, result.Status);
        Assert.Equal(Day(4), result.DecidedAt);
        Assert.Equal(ThesisStatus.Eligible, Assert.Single(_journal.Entries).Status);
        Assert.Equal(new[] { _thesis.Student.Id, _admin.Id }, _journal.Alerts.Select(a => a.RecipientId));
    }

    [Fact]
    public async Task SupervisorRejectsWithReasonAndReasonReachesStudent()
    {
        var result = await ServiceFor(_supervisor)
            .RejectAsync(_thesis.Id, "Chưa có kết quả thực nghiệm", 1, CancellationToken.None);

        Assert.Equal(ThesisStatus.NotEligible, result.Status);
        Assert.Equal("Chưa có kết quả thực nghiệm", result.Reason);
        var studentAlert = _journal.Alerts.Single(a => a.RecipientId == _thesis.Student.Id);
        Assert.Contains("Chưa có kết quả thực nghiệm", studentAlert.Body);
        var adminAlert = _journal.Alerts.Single(a => a.RecipientId == _admin.I        d);
        Assert.DoesNotContain("Chưa có kết quả thực nghiệm", adminAlert.Body);
    }

    [Fact]
    public async Task OtherLecturerCannotDecide()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            ServiceFor(_otherLecturer).ApproveAsync(_thesis.Id, 1, CancellationToken.None));
        Assert.Equal(ThesisStatus.FinalSubmitted, _thesis.Status);
        Assert.Empty(_journal.Alerts);
    }

    [Fact]
    public async Task StudentCannotDecide()
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            ServiceFor(_thesis.Student).ApproveAsync(_thesis.Id, 1, CancellationToken.None));
    }

    [Fact]
    public async Task WaitingListContainsOnlyUndecidedTheses()
    {
        var service = ServiceFor(_supervisor);
        var waiting = await service.WaitingAsync(_round.Id, CancellationToken.None);
        Assert.Equal(_thesis.Id, Assert.Single(waiting).ThesisId);

        await service.ApproveAsync(_thesis.Id, 1, CancellationToken.None);
        Assert.Empty(await service.WaitingAsync(_round.Id, CancellationToken.None));
    }

    [Fact]
    public async Task OutdatedReportVersionIsRejectedWithoutDecision()
    {
        await Assert.ThrowsAsync<ReportChangedException>(() =>
            ServiceFor(_supervisor).ApproveAsync(_thesis.Id, 2, CancellationToken.None));
        Assert.Equal(ThesisStatus.FinalSubmitted, _thesis.Status);
        Assert.Empty(_journal.Entries);
        Assert.Empty(_journal.Alerts);
    }

    private sealed class CurrentUser(User user) : ICurrentUser
    {
        public User User { get; } = user;
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class Journal : IDefenseJournal
    {
        public List<DefenseEvent> Entries { get; } = [];
        public List<Notification> Alerts { get; } = [];
        public void AddNotification(Notification notification) => Alerts.Add(notification);
        public void AddEntry(DefenseEvent change) => Entries.Add(change);
    }

    private sealed class FakeRepository(Thesis thesis, Guid adminId) : IDefenseRepository
    {
        public Task<IReadOnlyList<Thesis>> SupervisedAsync(Guid roundId, Guid lecturerId, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<Thesis>>(
                thesis.Round.Id == roundId && thesis.Supervisor.Id == lecturerId ? [thesis] : []);

        public Task<IReadOnlyList<Guid>> AdminsAsync(Guid thesisId, CancellationToken token) =>
            thesisId == thesis.Id
                ? Task.FromResult<IReadOnlyList<Guid>>([adminId])
                : throw new KeyNotFoundException();

        public Task<DefenseCandidateDto> ChangeAsync(Guid thesisId, Guid lecturerId,
            Func<Thesis, DefenseCandidateDto> change, CancellationToken token)
        {
            if (thesisId != thesis.Id || thesis.Supervisor.Id != lecturerId) throw new KeyNotFoundException();
            return Task.FromResult(change(thesis));
        }
    }
}
