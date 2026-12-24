using ThesisManagement.Application.Committees;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using ThesisManagement.Domain.ValueObjects;

namespace ThesisManagement.UnitTests;

public sealed class CommitteeServiceTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static DateTimeOffset Day(int day) => Start.AddDays(day);
    private static readonly DateTimeOffset Slot = Day(4).AddHours(2);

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
    private readonly Lecturer _supervisor, _reviewer, _chair, _secretary, _member, _spare;
    private readonly Thesis _first, _second, _draft;
    private readonly Journal _journal = new();
    private readonly FakeRepository _repository;
    private readonly Clock _clock = new() { Now = Day(4).AddHours(1) };

    public CommitteeServiceTests()
    {
        var department = new Department("IT");
        _supervisor = _admin.CreateLecturer("supervisor", "Supervisor", department);
        _reviewer = _admin.CreateLecturer("reviewer", "Reviewer", department);
        _chair = _admin.CreateLecturer("chair", "Chair", department);
        _secretary = _admin.CreateLecturer("secretary", "Secretary", department);
        _member = _admin.CreateLecturer("member", "Member", department);
        _spare = _admin.CreateLecturer("spare", "Spare", department);
        StudentRound[] entries =
        [
            _round.Enroll(_admin.CreateStudent("s1", "Student 1", "01"), 8, Start),
            _round.Enroll(_admin.CreateStudent("s2", "Student 2", "02"), 8, Start),
            _round.Enroll(_admin.CreateStudent("s3", "Student 3", "03"), 8, Start)
        ];
        var quota = _round.SetQuota(_supervisor, 3, Start);
        _round.Open(Start);
        _first = Prepare(entries[0], quota, publish: true);
        _second = Prepare(entries[1], quota, publish: true);
        _draft = Prepare(entries[2], quota, publish: false);
        _repository = new FakeRepository(_round, [_supervisor, _reviewer, _chair, _secretary, _member, _spare],
            [_first, _second, _draft]);
    }

    private Thesis Prepare(StudentRound entry, SupervisionQuota quota, bool publish)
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
        if (publish) review.Publish(Day(4).AddMinutes(15));
        return thesis;
    }

    private static CommitteeMemberInput[] Roster(Lecturer chair, Lecturer secretary, Lecturer member) =>
        [new(chair.Id, CommitteeRole.Chair), new(secretary.Id, CommitteeRole.Secretary), new(member.Id, CommitteeRole.Member)];

    private CommitteeInput Input(params Thesis[] theses) =>
        new(Slot, Slot.AddHours(2), Roster(_chair, _secretary, _member), theses.Select(t => t.Id).ToArray());

    private CommitteeService ServiceFor(User actor) =>
        new(_repository, new CurrentUser(actor), _clock,
            new CommitteePublisher([new CommitteeAudit(_journal), new CommitteeAlerts(_journal)]));

    [Fact]
    public async Task ReadyListShowsOnlyPublishedReviews()
    {
        var ready = await ServiceFor(_admin).ReadyAsync(_round.Id, CancellationToken.None);
        Assert.Equal(new[] { _first.Id, _second.Id }, ready.Select(r => r.ThesisId));
    }

    [Fact]
    public async Task CreateSchedulesThesesGrantsAccessAndNotifies()
    {
        var result = await ServiceFor(_admin).CreateAsync(_round.Id, Input(_first, _second), CancellationToken.None);

        Assert.Equal(3, result.Members.Count);
        Assert.Equal(ThesisStatus.Scheduled, _first.Status);
        Assert.Equal(ThesisStatus.Scheduled, _second.Status);
        Assert.Equal(6, _repository.Grants.Count(g => g.Scope == AccessScope.Committee && g.IsActive));
        Assert.Equal(CommitteeAction.Created, Assert.Single(_journal.Entries).Action);
        Assert.Equal(5, _journal.Alerts.Count);
        Assert.Contains(_journal.Alerts, a => a.RecipientId == _first.Student.Id);
        Assert.Contains(_journal.Alerts, a => a.RecipientId == _chair.Id);
    }

    [Fact]
    public async Task MissingRoleIsRejected()
    {
        var input = Input(_first) with
        {
            Members = [new(_chair.Id, CommitteeRole.Chair), new(_secretary.Id, CommitteeRole.Secretary)]
        };
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ServiceFor(_admin).CreateAsync(_round.Id, input, CancellationToken.None));
        AssertNothingSaved();
    }

    [Fact]
    public async Task SameLecturerInTwoRolesIsRejected()
    {
        var input = Input(_first) with { Members = Roster(_chair, _chair, _member) };
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ServiceFor(_admin).CreateAsync(_round.Id, input, CancellationToken.None));
        AssertNothingSaved();
    }

    [Fact]
    public async Task SupervisorCannotSitOnOwnThesisCommittee()
    {
        var input = Input(_first) with { Members = Roster(_supervisor, _secretary, _member) };
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ServiceFor(_admin).CreateAsync(_round.Id, input, CancellationToken.None));
        Assert.Equal("Supervisor in committee.", error.Message);
        AssertNothingSaved();
    }

    [Fact]
    public async Task LecturerInOverlappingCommitteeIsRejected()
    {
        var service = ServiceFor(_admin);
        await service.CreateAsync(_round.Id, Input(_first), CancellationToken.None);
        var overlapping = new CommitteeInput(Slot.AddHours(1), Slot.AddHours(3),
            Roster(_spare, _reviewer, _member), [_second.Id]);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateAsync(_round.Id, overlapping, CancellationToken.None));
        Assert.Equal("Committee schedule conflict.", error.Message);
        Assert.Equal(ThesisStatus.UnderReview, _second.Status);
    }

    [Fact]
    public async Task ThesisWithoutPublishedReviewCannotBeScheduled()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ServiceFor(_admin).CreateAsync(_round.Id, Input(_draft), CancellationToken.None));
        AssertNothingSaved();
    }

    [Fact]
    public async Task SlotBeforeReviewDeadlineIsRejected()
    {
        var input = Input(_first) with { Start = Day(4).AddMinutes(20), End = Day(4).AddHours(2) };
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ServiceFor(_admin).CreateAsync(_round.Id, input, CancellationToken.None));
        AssertNothingSaved();
    }

    [Fact]
    public async Task ChangingMemberRevokesOldAccessAndGrantsNew()
    {
        var service = ServiceFor(_admin);
        var created = await service.CreateAsync(_round.Id, Input(_first), CancellationToken.None);

        var result = await service.ChangeMembersAsync(_round.Id, created.Id,
            new MembersInput(Roster(_chair, _secretary, _spare)), CancellationToken.None);

        Assert.Contains(result.Members, m => m.LecturerId == _spare.Id && m.Role == CommitteeRole.Member);
        Assert.False(_repository.Grants.Single(g => g.GranteeId == _member.Id).IsActive);
        Assert.True(_repository.Grants.Single(g => g.GranteeId == _spare.Id).IsActive);
        Assert.Equal(3, _repository.Grants.Count(g => g.IsActive));
        Assert.Contains(_journal.Alerts, a => a.RecipientId == _member.Id && a.Body.Contains("không còn"));
        Assert.Equal(CommitteeAction.MembersChanged, _journal.Entries[^1].Action);
    }

    [Fact]
    public async Task ChangingMembersRechecksSupervisorRule()
    {
        var service = ServiceFor(_admin);
        var created = await service.CreateAsync(_round.Id, Input(_first), CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ChangeMembersAsync(_round.Id, created.Id,
            new MembersInput(Roster(_chair, _secretary, _supervisor)), CancellationToken.None));
    }

    [Fact]
    public async Task MembersCannotChangeOnceDefenseStarted()
    {
        var service = ServiceFor(_admin);
        var created = await service.CreateAsync(_round.Id, Input(_first), CancellationToken.None);
        _clock.Now = Slot;

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ChangeMembersAsync(_round.Id, created.Id,
            new MembersInput(Roster(_chair, _secretary, _spare)), CancellationToken.None));
    }

    [Fact]
    public async Task OnlyAdminCanManageCommittees()
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            ServiceFor(_chair).CreateAsync(_round.Id, Input(_first), CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            ServiceFor(_first.Student).ReadyAsync(_round.Id, CancellationToken.None));
    }

    private void AssertNothingSaved()
    {
        Assert.Empty(_repository.Committees);
        Assert.Empty(_repository.Grants);
        Assert.Empty(_journal.Alerts);
        Assert.Equal(ThesisStatus.UnderReview, _first.Status);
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

    private sealed class Journal : ICommitteeJournal
    {
        public List<CommitteeEvent> Entries { get; } = [];
        public List<Notification> Alerts { get; } = [];
        public void AddNotification(Notification notification) => Alerts.Add(notification);
        public void AddEntry(CommitteeEvent change) => Entries.Add(change);
    }

    private sealed class FakeRepository(ThesisRound round, IReadOnlyList<Lecturer> lecturers,
        IReadOnlyList<Thesis> theses) : ICommitteeRepository, ICommitteeWorkspace
    {
        public List<Committee> Committees { get; } = [];
        public List<AccessGrant> Grants { get; } = [];
        public ThesisRound Round => round;

        public Task<IReadOnlyList<Thesis>> UnderReviewAsync(Guid roundId, Guid adminId, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<Thesis>>(theses.Where(t => t.Status == ThesisStatus.UnderReview).ToList());

        public Task<IReadOnlyList<Thesis>> ScheduledAsync(Guid roundId, Guid adminId, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<Thesis>>(theses.Where(t => t.Committee is not null).ToList());

        public Task<T> ChangeAsync<T>(Guid roundId, Guid adminId, Func<ICommitteeWorkspace, Task<T>> change,
            CancellationToken token) => change(this);
        public Task<IReadOnlyList<Lecturer>> LecturersAsync(Guid[] ids, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<Lecturer>>(lecturers.Where(l => ids.Contains(l.Id)).ToList());

        public Task<IReadOnlyList<Thesis>> ThesesAsync(Guid[] ids, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<Thesis>>(theses.Where(t => ids.Contains(t.Id)).ToList());

        public Task<Committee?> CommitteeAsync(Guid committeeId, CancellationToken token) =>
            Task.FromResult(Committees.SingleOrDefault(c => c.Id == committeeId));

        public Task<IReadOnlyList<Thesis>> ScheduledAsync(Guid committeeId, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<Thesis>>(theses.Where(t => t.Committee?.Id == committeeId).ToList());

        public Task<IReadOnlyList<Committee>> OverlappingAsync(DateTimeOffset start, DateTimeOffset end,
            CancellationToken token) =>
            Task.FromResult<IReadOnlyList<Committee>>(Committees.Where(c => c.Start < end && start < c.End).ToList());

        public Task<IReadOnlyList<AccessGrant>> CommitteeGrantsAsync(Guid[] thesisIds, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<AccessGrant>>(Grants
                .Where(g => thesisIds.Contains(g.ThesisId) && g.Scope == AccessScope.Committee && g.IsActive).ToList());

        public void Add(Committee committee) => Committees.Add(committee);
        public void Add(AccessGrant grant) => Grants.Add(grant);
    }
}