using ThesisManagement.Application.PeerReview;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using ThesisManagement.Domain.ValueObjects;

namespace ThesisManagement.UnitTests;

public sealed class ReviewEvaluationServiceTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static DateTimeOffset Day(int day) => Start.AddDays(day);
    private static readonly DateTimeOffset AssignTime = Day(4).AddMinutes(10);
    private static readonly DateTimeOffset Deadline = Day(4).AddMinutes(30);
    private static readonly EvaluationInput Full =
        new("Kiến trúc rõ ràng", "Thiếu kiểm thử tải", "Vì sao chọn MySQL?");

    private static Milestone[] Dates() =>
    [
        new(MilestoneType.RegistrationStart, Start),
        new(MilestoneType.RegistrationEnd, Day(1)),
        new(MilestoneType.FirstProgress, Day(2)),
        new(MilestoneType.FirstComment, Day(2).AddHours(12)),
        new(MilestoneType.SecondProgress, Day(3)),
        new(MilestoneType.SecondComment, Day(3).AddHours(12)),
        new(MilestoneType.FinalReport, Day(4)),
        new(MilestoneType.PeerReview, Deadline),
        new(MilestoneType.Defense, Day(4).AddHours(6)),
        new(MilestoneType.ScoreEntry, Day(4).AddHours(12)),
        new(MilestoneType.Publication, Day(4).AddHours(18)),
        new(MilestoneType.RoundEnd, Day(5))
    ];

    private readonly Admin _admin = new("admin", "Admin");
    private readonly ThesisRound _round = new("Round", "2026-2027", Dates());
    private readonly Lecturer _supervisor;
    private readonly Lecturer _reviewer;
    private readonly Lecturer _otherLecturer;
    private readonly Thesis _thesis;
    private readonly Journal _journal = new();
    private readonly FakeRepository _repository;
    private readonly Clock _clock = new() { Now = AssignTime.AddMinutes(5) };

    public ReviewEvaluationServiceTests()
    {
        var department = new Department("IT");
        _supervisor = _admin.CreateLecturer("supervisor", "Supervisor", department);
        _reviewer = _admin.CreateLecturer("reviewer", "Reviewer", department);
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
        _thesis.ConfirmEligibility(Day(4));
        _thesis.AssignReviewer(_reviewer, AssignTime);
        _repository = new FakeRepository(_thesis, _admin.Id);
    }

    private ReviewEvaluationService ServiceFor(User actor) =>
        new(_repository, new CurrentUser(actor), _clock,
            new ReviewEvaluationPublisher([new ReviewEvaluationAudit(_journal), new ReviewEvaluationAlerts(_journal)]));

    [Fact]
    public async Task DraftIsSavedButNotPublishedNorAnnounced()
    {
        var result = await ServiceFor(_reviewer)
            .SaveDraftAsync(_thesis.Id, new("Kiến trúc rõ ràng", null, null), CancellationToken.None);

        Assert.Equal("Kiến trúc rõ ràng", result.Strengths);
        Assert.Null(result.Weaknesses);
        Assert.Null(result.PublishedAt);
        Assert.Equal(Deadline, result.Deadline);
        Assert.False(_thesis.Review!.Evaluation!.IsPublished);
        Assert.False(Assert.Single(_journal.Entries).Published);
        Assert.Empty(_journal.Alerts);
    }

    [Fact]
    public async Task DraftCanBeRevisedBeforePublishing()
    {
        var service = ServiceFor(_reviewer);
        await service.SaveDraftAsync(_thesis.Id, new("Bản đầu", null, null), CancellationToken.None);
        _clock.Now = _clock.Now.AddMinutes(1);

        var result = await service.SaveDraftAsync(_thesis.Id, Full, CancellationToken.None);

        Assert.Equal(Full.Strengths, result.Strengths);
        Assert.Equal(Full.Questions, result.Questions);
        Assert.Equal(_clock.Now, result.SavedAt);
        Assert.Equal(2, _journal.Entries.Count);
    }

    [Fact]
    public async Task PublishLocksEvaluationAndNotifiesStudentAndAdmin()
    {
        var result = await ServiceFor(_reviewer).PublishAsync(_thesis.Id, Full, CancellationToken.None);

        Assert.Equal(_clock.Now, result.PublishedAt);
        Assert.True(_thesis.Review!.Evaluation!.IsPublished);
        Assert.True(Assert.Single(_journal.Entries).Published);
        Assert.Equal(new[] { _thesis.Student.Id, _admin.Id }, _journal.Alerts.Select(a => a.RecipientId));
    }

    [Theory]
    [InlineData(null, "Hạn chế", "Câu hỏi")]
    [InlineData("Ưu điểm", "  ", "Câu hỏi")]
    [InlineData("Ưu điểm", "Hạn chế", null)]
    public async Task IncompleteEvaluationCannotBePublished(string? strengths, string? weaknesses, string? questions)
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => ServiceFor(_reviewer)
            .PublishAsync(_thesis.Id, new(strengths, weaknesses, questions), CancellationToken.None));

        Assert.False(_thesis.Review!.Evaluation!.IsPublished);
        Assert.Empty(_journal.Alerts);
    }

    [Fact]
    public async Task PublishedEvaluationIsLocked()
    {
        var service = ServiceFor(_reviewer);
        await service.PublishAsync(_thesis.Id, Full, CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SaveDraftAsync(_thesis.Id, new("Sửa lại", null, null), CancellationToken.None));
        Assert.Equal(Full.Strengths, _thesis.Review!.Evaluation!.Strengths);
    }

    [Fact]
    public async Task EvaluationClosesAtReviewDeadline()
    {
        _clock.Now = Deadline;

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ServiceFor(_reviewer).SaveDraftAsync(_thesis.Id, Full, CancellationToken.None));
        Assert.Null(_thesis.Review!.Evaluation);
    }

    [Fact]
    public async Task OtherLecturerAndSupervisorCannotSeeOrEvaluate()
    {
        foreach (var lecturer in new[] { _otherLecturer, _supervisor })
        {
            var service = ServiceFor(lecturer);
            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.GetAsync(_thesis.Id, CancellationToken.None));
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                service.SaveDraftAsync(_thesis.Id, Full, CancellationToken.None));
        }
        Assert.Null(_thesis.Review!.Evaluation);
    }

    [Fact]
    public async Task StudentCannotEvaluate()
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            ServiceFor(_thesis.Student).SaveDraftAsync(_thesis.Id, Full, CancellationToken.None));
    }

    [Fact]
    public async Task RevokedAccessBlocksEvaluation()
    {
        _repository.Revoked = true;

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            ServiceFor(_reviewer).PublishAsync(_thesis.Id, Full, CancellationToken.None));
        Assert.Null(_thesis.Review!.Evaluation);
    }

    [Fact]
    public async Task ReviewerSeesOwnDraft()
    {
        var service = ServiceFor(_reviewer);
        await service.SaveDraftAsync(_thesis.Id, Full, CancellationToken.None);

        var result = await service.GetAsync(_thesis.Id, CancellationToken.None);

        Assert.Equal(Full.Weaknesses, result.Weaknesses);
        Assert.Null(result.PublishedAt);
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

    private sealed class Journal : IReviewEvaluationJournal
    {
        public List<ReviewEvaluationEvent> Entries { get; } = [];
        public List<Notification> Alerts { get; } = [];
        public void AddNotification(Notification notification) => Alerts.Add(notification);
        public void AddEntry(ReviewEvaluationEvent change) => Entries.Add(change);
    }

    // Giả lập quyền UC11: chỉ giảng viên phản biện được phân công, quyền chưa thu hồi.
    private sealed class FakeRepository(Thesis thesis, Guid adminId) : IReviewEvaluationRepository
    {
        public bool Revoked { get; set; }

        private Thesis? Find(Guid thesisId, Guid reviewerId) =>
            !Revoked && thesisId == thesis.Id && thesis.Review?.Reviewer.Id == reviewerId ? thesis : null;

        public Task<Thesis?> ReadAsync(Guid thesisId, Guid reviewerId, CancellationToken token) =>
            Task.FromResult(Find(thesisId, reviewerId));

        public Task<IReadOnlyList<Guid>> AdminsAsync(Guid thesisId, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<Guid>>([adminId]);

        public Task<EvaluationDto> ChangeAsync(Guid thesisId, Guid reviewerId,
            Func<Thesis, EvaluationDto> change, CancellationToken token) =>
            Task.FromResult(change(Find(thesisId, reviewerId) ?? throw new KeyNotFoundException()));
    }
}