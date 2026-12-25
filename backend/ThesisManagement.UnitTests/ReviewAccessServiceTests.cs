using ThesisManagement.Application.PeerReview;
using ThesisManagement.Application.Progress;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using ThesisManagement.Domain.ValueObjects;

namespace ThesisManagement.UnitTests;

public sealed class ReviewAccessServiceTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static DateTimeOffset Day(int day) => Start.AddDays(day);
    private static readonly DateTimeOffset AssignTime = Day(4).AddMinutes(10);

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
    private readonly Lecturer _reviewer;
    private readonly Lecturer _otherLecturer;
    private readonly Thesis _thesis;
    private readonly AccessStore _store;

    public ReviewAccessServiceTests()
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
        _store = new AccessStore(_thesis);
    }

    private AccessGrant AssignAndGrant()
    {
        _thesis.AssignReviewer(_reviewer, AssignTime);
        return new ReviewAccessService(_store).Grant(_thesis, AssignTime);
    }

    private ReviewDossierService DossierFor(User actor) => new(_store, new CurrentUser(actor), new Files());

    [Fact]
    public void GrantGivesReviewerActiveReadAccess()
    {
        var grant = AssignAndGrant();

        Assert.Same(grant, Assert.Single(_store.Grants));
        Assert.Equal(_reviewer.Id, grant.GranteeId);
        Assert.Equal(_thesis.Id, grant.ThesisId);
        Assert.Equal(AccessScope.Review, grant.Scope);
        Assert.Equal(AssignTime, grant.GrantedAt);
        Assert.True(grant.IsActive);
    }

    [Fact]
    public void GrantRequiresReviewAssignment()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            new ReviewAccessService(_store).Grant(_thesis, AssignTime));

        Assert.Equal("Review assignment required.", error.Message);
        Assert.Empty(_store.Grants);
    }

    [Fact]
    public void GrantCannotPredateAssignment()
    {
        _thesis.AssignReviewer(_reviewer, AssignTime);

        Assert.Throws<InvalidOperationException>(() =>
            new ReviewAccessService(_store).Grant(_thesis, AssignTime.AddTicks(-1)));
        Assert.Empty(_store.Grants);
    }

    [Fact]
    public async Task ReviewerReadsFinalReportAndBothPublishedComments()
    {
        AssignAndGrant();

        var dossier = await DossierFor(_reviewer).DossierAsync(_thesis.Id, CancellationToken.None);

        Assert.Equal("Quản lý đồ án", dossier.FinalReport!.Title);
        Assert.Equal("Supervisor", dossier.SupervisorName);
        Assert.Equal(new[] { 1, 2 }, dossier.Comments.Select(c => c.Stage));
        Assert.All(dossier.Comments, c => Assert.Equal("Đạt yêu cầu", c.Content));
    }

    [Fact]
    public async Task ReviewerSeesAssignedThesisInList()
    {
        AssignAndGrant();

        var item = Assert.Single(await DossierFor(_reviewer).AssignedAsync(CancellationToken.None));

        Assert.Equal(_thesis.Id, item.ThesisId);
        Assert.Equal(AssignTime, item.AssignedAt);
        Assert.Equal(_thesis.Round.Id, item.RoundId);
    }

    [Fact]
    public async Task LecturerWithoutGrantCannotReadDossier()
    {
        AssignAndGrant();

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            DossierFor(_otherLecturer).DossierAsync(_thesis.Id, CancellationToken.None));
    }

    [Fact]
    public async Task StudentCannotUseReviewerDossier()
    {
        AssignAndGrant();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            DossierFor(_thesis.Student).DossierAsync(_thesis.Id, CancellationToken.None));
    }

    [Fact]
    public async Task RevokedGrantBlocksReadingAndCannotBeRevokedTwice()
    {
        var grant = AssignAndGrant();
        grant.Revoke(AssignTime.AddMinutes(1));

        Assert.False(grant.IsActive);
        Assert.Throws<InvalidOperationException>(() => grant.Revoke(AssignTime.AddMinutes(2)));
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            DossierFor(_reviewer).DossierAsync(_thesis.Id, CancellationToken.None));
    }

    [Fact]
    public async Task ReviewerDownloadsOfficialFinalReport()
    {
        AssignAndGrant();

        var file = await DossierFor(_reviewer).DownloadFinalAsync(_thesis.Id, CancellationToken.None);

        Assert.Equal("bao-cao.pdf", file.File.FileName);
    }

    private sealed class CurrentUser(User user) : ICurrentUser
    {
        public User User { get; } = user;
    }

    private sealed class Files : IPrivateFiles
    {
        public Task<FileRef> StageAsync(Upload input, long limit, bool pdfOnly, CancellationToken token) =>
            throw new NotSupportedException();

        public Task<Download> ReadAsync(FileRef file, CancellationToken token) =>
            Task.FromResult(new Download(file, [1, 2, 3]));
    }

    private sealed class AccessStore(Thesis thesis) : IReviewAccessStore
    {
        public List<AccessGrant> Grants { get; } = [];
        public void Add(AccessGrant grant) => Grants.Add(grant);

        private bool Allowed(Guid lecturerId) =>
            Grants.Any(g => g.GranteeId == lecturerId && g.ThesisId == thesis.Id && g.IsActive);

        public Task<IReadOnlyList<Thesis>> GrantedAsync(Guid lecturerId, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<Thesis>>(Allowed(lecturerId) ? [thesis] : []);

        public Task<Thesis?> DossierAsync(Guid thesisId, Guid lecturerId, CancellationToken token) =>
            Task.FromResult(thesisId == thesis.Id && Allowed(lecturerId) ? thesis : null);
    }
}