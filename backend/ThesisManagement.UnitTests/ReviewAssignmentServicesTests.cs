using ThesisManagement.Application.PeerReview;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using ThesisManagement.Domain.ValueObjects;
using ThesisManagement.Application.Progress;

namespace ThesisManagement.UnitTests;

public sealed class ReviewAssignmentServiceTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static DateTimeOffset Day(int day) => Start.AddDays(day);
    private static readonly DateTimeOffset AssignTime = Day(4).AddMinutes(10);
    private static readonly DateTimeOffset ReviewDeadline = Day(4).AddMinutes(30);

    private static Milestone[] Dates() =>
    [
        new(MilestoneType.RegistrationStart, Start),
        new(MilestoneType.RegistrationEnd, Day(1)),
        new(MilestoneType.FirstProgress, Day(2)),
        new(MilestoneType.FirstComment, Day(2).AddHours(12)),
        new(MilestoneType.SecondProgress, Day(3)),
        new(MilestoneType.SecondComment, Day(3).AddHours(12)),
        new(MilestoneType.FinalReport, Day(4)),
        new(MilestoneType.PeerReview, ReviewDeadline),
        new(MilestoneType.Defense, Day(4).AddHours(6)),
        new(MilestoneType.ScoreEntry, Day(4).AddHours(12)),
        new(MilestoneType.Publication, Day(4).AddHours(18)),
        new(MilestoneType.RoundEnd, Day(5))
    ];

    private readonly Admin _admin = new("admin", "Admin");
    private readonly ThesisRound _round = new("Round", "2026-2027", Dates());
    private readonly Lecturer _supervisor;
    private readonly Lecturer _reviewer;
    private readonly Lecturer _otherReviewer;
    private readonly Thesis _thesis;
    private readonly Journal _journal = new();
    private readonly AccessStore _access = new();
    private readonly FakeRepository _repository;

    public ReviewAssignmentServiceTests()
    {
        var department = new Department("IT");
        _supervisor = _admin.CreateLecturer("supervisor", "Supervisor", department);
        _reviewer = _admin.CreateLecturer("reviewer", "Reviewer", department);
        _otherReviewer = _admin.CreateLecturer("other", "Other", department);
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
        _thesis.ConfirmEligibility(Day(4));
        _repository = new FakeRepository(_thesis, [_supervisor, _reviewer, _otherReviewer]);
    }

    private ReviewAssignmentService ServiceFor(User actor, DateTimeOffset? now = null)
    {
        var clock = new FixedClock(now ?? AssignTime);
        return new(_repository, new CurrentUser(actor), clock, new ReviewerRooms(clock), new ReviewAccessService(_access),
            new ReviewAssignmentPublisher([new ReviewAssignmentAudit(_journal), new ReviewAssignmentAlerts(_journal)]));
    }

    [Fact]
    public async Task AdminAssignsReviewerOpensChatAndNotifiesReviewerAndStudent()
    {
        var result = await ServiceFor(_admin).AssignAsync(_thesis.Id, _reviewer.Id, CancellationToken.None);

        Assert.Equal(ThesisStatus.UnderReview, result.Status);
        Assert.Equal(_reviewer.Id, result.ReviewerId);
        Assert.Equal(AssignTime, result.AssignedAt);
        Assert.Same(_reviewer, _thesis.Review!.Reviewer);
        Assert.Equal(_reviewer.Id, _thesis.ReviewerChat!.LecturerId);
        Assert.Equal(_thesis.ReviewerChat.Id, result.ChatId);
        Assert.Equal(_admin.Id, Assert.Single(_journal.Entries).AdminId);
        Assert.Equal(new[] { _reviewer.Id, _thesis.Student.Id }, _journal.Alerts.Select(a => a.RecipientId));
        var grant = Assert.Single(_access.Grants);
        Assert.Equal(_reviewer.Id, grant.GranteeId);
        Assert.Equal(AccessScope.Review, grant.Scope);
    }

    [Fact]
    public async Task SupervisorCannotBeReviewer()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ServiceFor(_admin).AssignAsync(_thesis.Id, _supervisor.Id, CancellationToken.None));

        Assert.Equal("Reviewer is supervisor.", error.Message);
        Assert.Null(_thesis.Review);
        Assert.Null(_thesis.ReviewerChat);
        Assert.Equal(ThesisStatus.Eligible, _thesis.Status);
        Assert.Empty(_journal.Alerts);
        Assert.Empty(_access.Grants);
    }

    [Fact]
    public async Task ThesisCannotHaveTwoReviewers()
    {
        var service = ServiceFor(_admin);
        await service.AssignAsync(_thesis.Id, _reviewer.Id, CancellationToken.None);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.AssignAsync(_thesis.Id, _otherReviewer.Id, CancellationToken.None));

        Assert.Equal("Thesis not eligible.", error.Message);
        Assert.Same(_reviewer, _thesis.Review!.Reviewer);
        Assert.Single(_journal.Entries);
    }

    [Fact]
    public async Task CannotAssignAfterPeerReviewDeadline()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ServiceFor(_admin, ReviewDeadline).AssignAsync(_thesis.Id, _reviewer.Id, CancellationToken.None));

        Assert.Equal("Review period closed.", error.Message);
        Assert.Null(_thesis.Review);
    }

    [Fact]
    public async Task LecturerCannotAssign()
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            ServiceFor(_supervisor).AssignAsync(_thesis.Id, _reviewer.Id, CancellationToken.None));
        Assert.Null(_thesis.Review);
    }

    [Fact]
    public async Task UnknownReviewerIsNotFound()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            ServiceFor(_admin).AssignAsync(_thesis.Id, Guid.NewGuid(), CancellationToken.None));
        Assert.Empty(_journal.Entries);
    }

    [Fact]
    public async Task WaitingListContainsOnlyEligibleThesesWithoutReviewer()
    {
        var service = ServiceFor(_admin);
        var waiting = await service.WaitingAsync(_round.Id, CancellationToken.None);
        Assert.Equal(_thesis.Id, Assert.Single(waiting).ThesisId);

        await service.AssignAsync(_thesis.Id, _reviewer.Id, CancellationToken.None);
        Assert.Empty(await service.WaitingAsync(_round.Id, CancellationToken.None));
    }

    private sealed class CurrentUser(User user) : ICurrentUser
    {
        public User User { get; } = user;
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class Journal : IReviewAssignmentJournal
    {
        public List<ReviewAssignedEvent> Entries { get; } = [];
        public List<Notification> Alerts { get; } = [];
        public void AddNotification(Notification notification) => Alerts.Add(notification);
        public void AddEntry(ReviewAssignedEvent change) => Entries.Add(change);
    }

    private sealed class FakeRepository(Thesis thesis, IReadOnlyList<Lecturer> lecturers) : IReviewAssignmentRepository
    {
        public Task<IReadOnlyList<Thesis>> WaitingAsync(Guid roundId, Guid adminId, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<Thesis>>(thesis.Round.Id == roundId ? [thesis] : []);

        public Task<IReadOnlyList<Lecturer>> LecturersAsync(Guid roundId, Guid adminId, CancellationToken token) =>
            Task.FromResult(lecturers);

        public Task<ReviewAssignmentDto> AssignAsync(Guid thesisId, Guid reviewerId, Guid adminId,
            Func<Thesis, Lecturer, ReviewAssignmentDto> assign, CancellationToken token)
        {
            if (thesisId != thesis.Id) throw new KeyNotFoundException();
            var reviewer = lecturers.SingleOrDefault(l => l.Id == reviewerId) ?? throw new KeyNotFoundException();
            return Task.FromResult(assign(thesis, reviewer));
        }
    }
    private sealed class AccessStore : IReviewAccessStore
    {
        public List<AccessGrant> Grants { get; } = [];
        public void Add(AccessGrant grant) => Grants.Add(grant);

        public Task<IReadOnlyList<Thesis>> GrantedAsync(Guid lecturerId, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<Thesis>>([]);

        public Task<Thesis?> DossierAsync(Guid thesisId, Guid lecturerId, CancellationToken token) =>
            Task.FromResult<Thesis?>(null);
    }
}