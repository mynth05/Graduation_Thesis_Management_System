using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using ThesisManagement.Domain.ValueObjects;

namespace ThesisManagement.UnitTests;

public sealed class DomainTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static DateTimeOffset Day(int day) => Start.AddDays(day);
    private static DateTimeOffset BeforeDay(int day) => Day(day).AddTicks(-1);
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
    private readonly Department _department = new("IT");
    private readonly ThesisRound _round = new("Round", "2026-2027", Dates());
    private readonly StudentRound _student;
    private readonly Lecturer _supervisor;
    private readonly Lecturer _reviewer;
    private readonly Lecturer _secretary;
    private readonly Lecturer _member;
    private readonly SupervisionQuota _quota;
    private readonly FileRef _pdf = new("file.PDF", "application/pdf", 100 * 1024 * 1024, "key");
    private readonly ScoreWeights _weights = new(0.2m, 0.3m, 0.5m);

    public DomainTests()
    {
        _student = _round.Enroll(_admin.CreateStudent("s", "Student", "01"), 8, Start);
        Lecturer Create(string name) => _admin.CreateLecturer(name, name, _department);
        _supervisor = Create("supervisor");
        _reviewer = Create("reviewer");
        _secretary = Create("secretary");
        _member = Create("member");
        _quota = _round.SetQuota(_supervisor, 1, Start);
        _round.Open(Start);
    }

    private Thesis Approve() => _student.Register(_quota, Start).Approve(Start);

    private Thesis WithComments()
    {
        var thesis = Approve();
        foreach (var stage in thesis.Progress)
        {
            stage.CommentOnProgress("Missing report", stage.SubmissionDeadline.At);
            stage.PublishComment(stage.SubmissionDeadline.At);
        }
        return thesis;
    }

    private Thesis Reviewed(bool publish = true)
    {
        var thesis = WithComments();
        thesis.SubmitFinal("Title", _pdf, BeforeDay(4));
        thesis.ConfirmEligibility(Day(4));
        var review = thesis.AssignReviewer(_reviewer, Day(4));
        review.Evaluate("Ready", "Gaps", "Why?", Day(4));
        if (publish) review.Publish(Day(4));
        return thesis;
    }

    private Committee Panel(Lecturer? chair = null, int hour = 1) =>
        new(_round, Day(4).AddHours(hour), Day(4).AddHours(hour + 2),
        [
            new(chair ?? _reviewer, CommitteeRole.Chair),
            new(_secretary, CommitteeRole.Secretary),
            new(_member, CommitteeRole.Member)
        ]);

    private Result Graded(bool complete = true)
    {
        var thesis = Reviewed();
        thesis.Schedule(Panel(), Day(4));
        var result = thesis.Result;
        var now = Day(4).AddHours(7);
        result.Record(new SupervisorScore(_supervisor, 9), now);
        result.Record(new ReviewerScore(_reviewer, 7), now);
        result.Record(new DefenseScoreSheet(_reviewer, 6), now);
        result.Record(new DefenseScoreSheet(_secretary, 8), now);
        if (complete) result.Record(new DefenseScoreSheet(_member, 10), now);
        return result;
    }

    [Fact]
    public void DefaultLimitAcceptsEight()
    {
        Assert.True(_student.IsEligible);
        Assert.Equal(RequestStatus.Pending, _student.Register(_quota, BeforeDay(1)).Status);
    }

    [Fact]
    public void ExcessCreditsBlockRegistration()
    {
        var student = _student;
        student.UpdateCredits(9, Start);
        Assert.Throws<InvalidOperationException>(() => student.Register(_quota, Start));
    }

    [Fact]
    public void CustomCreditLimitApplies()
    {
        var round = new ThesisRound("Custom", "2026-2027", Dates(), 7);
        Assert.False(round.Enroll(_student.Student, 8, Start).IsEligible);
    }

    [Fact]
    public void RegistrationOutsideWindowRejected()
    {
        Assert.Throws<InvalidOperationException>(() => _student.Register(_quota, Start.AddTicks(-1)));
        Assert.Throws<InvalidOperationException>(() => _student.Register(_quota, Day(1).AddTicks(1)));
    }

    [Fact]
    public void PendingRequestBlocksAnother()
    {
        _student.Register(_quota, Start);
        Assert.Throws<InvalidOperationException>(() => _student.Register(_round.SetQuota(_reviewer, 2, Start), Start));
    }

    [Fact]
    public void BlankReasonLeavesPending()
    {
        var request = _student.Register(_quota, Start);
        Assert.Throws<ArgumentException>(() => request.Reject(" ", Start));
        Assert.Equal(RequestStatus.Pending, request.Status);
    }

    [Fact]
    public void RejectedStudentCanRetry()
    {
        var request = _student.Register(_quota, Start);
        request.Reject("Full", Start);
        Assert.Throws<InvalidOperationException>(() => request.Approve(Start));
        Assert.NotSame(request, _student.Register(_quota, Start));
        Assert.Equal("Full", _student.Requests[0].RejectionReason);
    }

    [Fact]
    public void ApprovalCreatesSingleThesis()
    {
        var thesis = Approve();
        Assert.Same(thesis, _student.Thesis);
        Assert.Same(_supervisor, thesis.Supervisor);
        Assert.Equal(2, thesis.Progress.Count);
        Assert.Empty(thesis.Chat.Read(_supervisor));
        Assert.Throws<InvalidOperationException>(() => _student.Register(_quota, Start));
        Assert.Throws<InvalidOperationException>(() => _student.LatestRequest!.Approve(Start));
    }

    [Fact]
    public void ApprovalRechecksLastPlaceWithoutLosingPendingRequest()
    {
        var first = _student.Register(_quota, Start, " Research proposal ");
        var second = _round.Enroll(_admin.CreateStudent("s2", "Second", "02"), 0, Start);
        var request = second.Register(_quota, Start);
        Assert.Equal("Research proposal", first.Message);
        Assert.Equal(0, _quota.Accepted);
        first.Approve(Start);
        Assert.Throws<InvalidOperationException>(() => request.Approve(Start));
        Assert.Equal(1, _quota.Accepted);
        Assert.Null(second.Thesis);
        Assert.Null(request.DecidedAt);
        Assert.Equal(RequestStatus.Pending, request.Status);
    }

    [Fact]
    public void FullQuotaRejectsRegistrationWithoutBlockingOtherLecturers()
    {
        Approve();
        var second = _round.Enroll(_admin.CreateStudent("s2", "Second", "02"), 0, Start);
        Assert.False(_quota.HasRoom);
        Assert.Throws<InvalidOperationException>(() => second.Register(_quota, Start));
        Assert.Empty(second.Requests);
        Assert.Equal(1, _quota.Accepted);
        var alternate = _round.SetQuota(_reviewer, 1, Start);
        Assert.Equal(RequestStatus.Pending, second.Register(alternate, Start).Status);
    }

    [Fact]
    public void ChatExcludesOutsiders()
    {
        var chat = Approve().Chat;
        Assert.Throws<UnauthorizedAccessException>(() => chat.Read(_admin));
        Assert.Throws<UnauthorizedAccessException>(() => chat.Send(_reviewer, "Hi", Start));
    }

    [Fact]
    public void ClosedChatRetainsMessages()
    {
        var chat = Approve().Chat;
        chat.Send(_student.Student, "Hello", Start);
        Assert.Throws<InvalidOperationException>(() => chat.Send(_supervisor, "Late", Day(5)));
        Assert.Equal("Hello", Assert.Single(chat.Read(_supervisor)).Body);
    }

    [Fact]
    public void LateProgressRejected()
    {
        var stage = Approve().Progress[0];
        Assert.Throws<InvalidOperationException>(() => stage.Submit(_pdf, Day(2).AddTicks(1)));
    }

    [Fact]
    public void LatestProgressIsOfficial()
    {
        var stage = Approve().Progress[0];
        stage.Submit(_pdf, Day(1));
        stage.Submit(_pdf, BeforeDay(2));
        Assert.Equal(2, stage.Versions.Count);
        Assert.Equal(BeforeDay(2), stage.Official!.SubmittedAt);
    }

    [Fact]
    public void PublishedCommentLocksSubmissionAndText()
    {
        var stage = Approve().Progress[0];
        stage.Submit(_pdf, Day(1));
        stage.CommentOnProgress("Draft", Day(1));
        stage.CommentOnProgress("Ready", Day(1));
        stage.PublishComment(Day(1));
        Assert.Throws<InvalidOperationException>(() => stage.CommentOnProgress("Changed", Day(2)));
        Assert.Throws<InvalidOperationException>(() => stage.Submit(_pdf, BeforeDay(2)));
        Assert.Equal("Ready", stage.PublishedComment!.Content);
    }

    [Fact]
    public void MissingSubmissionIsPublishedOnlyAfterSubmissionDeadline()
    {
        var stage = Approve().Progress[0];
        stage.CommentOnProgress("No report", Day(1));
        Assert.Throws<InvalidOperationException>(() => stage.PublishComment(BeforeDay(2)));
        Assert.False(stage.IsPublished);
        stage.PublishComment(Day(2));
        Assert.True(stage.PublishedComment!.MissingSubmission);
    }

    [Fact]
    public void OnePublishedCommentIsInsufficient()
    {
        var thesis = Approve();
        thesis.Progress[0].CommentOnProgress("Done", Day(2));
        thesis.Progress[0].PublishComment(Day(2));
        Assert.Throws<InvalidOperationException>(() => thesis.SubmitFinal("Title", _pdf, BeforeDay(4)));
    }

    [Fact]
    public void MissingProgressStillAllowsEvaluation()
    {
        var thesis = WithComments();
        thesis.SubmitFinal("First", _pdf, Day(3));
        thesis.SubmitFinal("Second", _pdf, BeforeDay(4));
        Submission report = Assert.IsType<FinalReport>(thesis.OfficialReport);
        Assert.Equal(MilestoneType.FinalReport, report.Stage);
        Assert.Equal("Second", thesis.OfficialReport!.Title);
    }

    [Fact]
    public void InvalidReplacementPreservesOfficialReport()
    {
        var thesis = WithComments();
        thesis.SubmitFinal("Original", _pdf, Day(3));
        var large = new FileRef("file.pdf", "application/pdf", _pdf.SizeBytes + 1, "large");
        Assert.Throws<InvalidOperationException>(() => thesis.SubmitFinal("New", large, BeforeDay(4)));
        Assert.Equal("Original", thesis.OfficialReport!.Title);
    }

    [Fact]
    public void FinalRequiresTitleAndPdf()
    {
        var thesis = WithComments();
        Assert.Throws<ArgumentException>(() => thesis.SubmitFinal(" ", _pdf, BeforeDay(4)));
        var fake = new FileRef("file.pdf", "text/plain", 1, "fake");
        Assert.Throws<InvalidOperationException>(() => thesis.SubmitFinal("Title", fake, BeforeDay(4)));
    }

    [Fact]
    public void LateFinalRejected()
    {
        var thesis = WithComments();
        Assert.Throws<InvalidOperationException>(() => thesis.SubmitFinal("Title", _pdf, Day(4).AddTicks(1)));
    }

    [Fact]
    public void EligibilityRequiredForReview()
    {
        var thesis = WithComments();
        thesis.SubmitFinal("Title", _pdf, BeforeDay(4));
        Assert.Throws<InvalidOperationException>(() => thesis.AssignReviewer(_reviewer, Day(4)));
    }

    [Fact]
    public void SupervisorCannotReview()
    {
        var thesis = WithComments();
        thesis.SubmitFinal("Title", _pdf, BeforeDay(4));
        thesis.ConfirmEligibility(Day(4));
        Assert.Throws<InvalidOperationException>(() => thesis.AssignReviewer(_supervisor, Day(4)));
    }

    [Fact]
    public void DraftReviewBlocksScheduling()
    {
        var thesis = Reviewed(false);
        Assert.Throws<InvalidOperationException>(() => thesis.Schedule(Panel(), Day(4)));
    }

    [Fact]
    public void SupervisorCannotSitOnPanel()
    {
        var thesis = Reviewed();
        Assert.Throws<InvalidOperationException>(() => thesis.Schedule(Panel(_supervisor), Day(4)));
    }

    [Fact]
    public void DuplicateMemberRejected()
    {
        Assert.Throws<InvalidOperationException>(() => Panel(_member));
    }

    [Fact]
    public void IncompletePanelRejected()
    {
        Assert.Throws<InvalidOperationException>(() => new Committee(_round, Day(4), Day(5), Panel().Members.Take(2)));
    }

    [Fact]
    public void OverlappingPanelsConflictButAdjacentDoNot()
    {
        Assert.True(Panel().ConflictsWith(Panel(hour: 2)));
        Assert.False(Panel().ConflictsWith(Panel(hour: 3)));
    }

    [Fact]
    public void ScoresValidatedBeforeRounding()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SupervisorScore(_supervisor, -0.01m));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ReviewerScore(_reviewer, 10.01m));
        Assert.Equal(8.6m, new SupervisorScore(_supervisor, 8.55m).Value);
    }

    [Fact]
    public void ReplaceableReportCannotBeGraded()
    {
        var thesis = WithComments();
        thesis.SubmitFinal("Draft", _pdf, Day(3));
        Assert.Throws<InvalidOperationException>(() =>
            thesis.Result.Record(new SupervisorScore(_supervisor, 8), Day(3)));
    }

    [Fact]
    public void OutsiderCannotSupplyThirdDefenseScore()
    {
        var result = Graded(false);
        Assert.Throws<InvalidOperationException>(() =>
            result.Record(new DefenseScoreSheet(_supervisor, 10), Day(4).AddHours(7)));
    }

    [Fact]
    public void TwoSheetsCannotPublish()
    {
        var result = Graded(false);
        Assert.Throws<InvalidOperationException>(() => result.Record(new DefenseScoreSheet(_reviewer, 9), Day(4).AddHours(18)));
        Assert.Throws<InvalidOperationException>(() => result.Publish(_admin, _weights, Day(4).AddHours(18)));
    }

    [Fact]
    public void CompleteScoresHiddenUntilPublication()
    {
        var result = Graded();
        Assert.Throws<InvalidOperationException>(() => result.ReadPublished());
    }

    [Fact]
    public void ReviewerCanAlsoGradeDefense()
    {
        var result = Graded();
        result.Publish(_admin, _weights, Day(4).AddHours(18));
        Assert.Equal(new PublishedGrades(9, 7, 8, 7.9m), result.ReadPublished());
    }

    [Fact]
    public void CorrectionRequiresAudit()
    {
        var result = Graded();
        var now = Day(4).AddHours(18);
        result.Publish(_admin, _weights, now);
        Assert.Throws<InvalidOperationException>(() => result.Record(new SupervisorScore(_supervisor, 10), now));
        Assert.Throws<ArgumentException>(() => result.Correct(_admin, ScoreType.Supervisor, _supervisor.Id, 10, " ", now));
        Assert.Equal(9m, result.ReadPublished().Supervisor);
        result.Correct(_admin, ScoreType.Supervisor, _supervisor.Id, 10, "Correction", now);
        Assert.Equal(9m, Assert.Single(result.History(_admin)).PreviousValue);
        Assert.Equal(8.1m, result.ReadPublished().Total);
    }

    [Fact]
    public void RoundEndLocksCorrections()
    {
        var result = Graded();
        result.Publish(_admin, _weights, Day(4).AddHours(18));
        Assert.Throws<InvalidOperationException>(() => result.Correct(_admin, ScoreType.Reviewer, _reviewer.Id, 10, "Correction", Day(5)));
        Assert.Empty(result.History(_admin));
    }

    [Fact]
    public void RoundEndLocksPendingDecisionsAndComments()
    {
        var request = _student.Register(_quota, Start);
        Assert.Throws<InvalidOperationException>(() => request.Reject("Late", Day(5)));
        var thesis = request.Approve(Start);
        Assert.Throws<InvalidOperationException>(() => thesis.Progress[0].CommentOnProgress("Late", Day(5)));
    }

    [Fact]
    public void WrongRoundCannotConsumeQuota()
    {
        var other = new ThesisRound("Other", "2026-2027", Dates());
        var quota = other.SetQuota(_supervisor, 1, Start);
        Assert.Throws<InvalidOperationException>(() => _student.Register(quota, Start));
        Assert.Empty(_student.Requests);
    }

    [Fact]
    public void ZeroQuotaBlocksRegistration()
    {
        var quota = _round.SetQuota(_supervisor, 0, Start);
        Assert.Throws<InvalidOperationException>(() => _student.Register(quota, Start));
        Assert.Empty(_student.Requests);
        Assert.Equal(0, quota.Accepted);
    }

    [Fact]
    public void DisabledLecturerCannotDecide()
    {
        var request = _student.Register(_quota, Start);
        _supervisor.Disable();
        Assert.Throws<InvalidOperationException>(() => request.Reject("No", Start));
        Assert.Throws<InvalidOperationException>(() => request.Approve(Start));
        Assert.Equal(RequestStatus.Pending, request.Status);
    }

    [Fact]
    public void RetryCannotPredateRejection()
    {
        _student.Register(_quota, Start).Reject("No", BeforeDay(1));
        Assert.Throws<InvalidOperationException>(() => _student.Register(_quota, Start));
        Assert.Equal(2, _student.Register(_quota, BeforeDay(1)).Sequence);
    }

    [Fact]
    public void ApprovalSetsEarliestActivityTime()
    {
        var thesis = _student.Register(_quota, Start).Approve(Day(1));
        Assert.Throws<InvalidOperationException>(() => thesis.Chat.Send(_supervisor, "Early", Start));
        Assert.Throws<InvalidOperationException>(() => thesis.Progress[0].Submit(_pdf, Start));
        Assert.Empty(thesis.Chat.Read(_supervisor));
    }

    [Fact]
    public void ChatSnapshotDoesNotLeakFutureMessages()
    {
        var chat = Approve().Chat;
        var snapshot = chat.Read(_supervisor);
        _supervisor.Disable();
        chat.Send(_student.Student, "Private", Start);
        Assert.Empty(snapshot);
        Assert.Throws<InvalidOperationException>(() => chat.Read(_supervisor));
    }

    [Fact]
    public void SameInstantSubmissionsHaveDistinctVersions()
    {
        var stage = Approve().Progress[0];
        stage.Submit(_pdf, BeforeDay(2));
        stage.Submit(new FileRef("v2.pdf", "application/pdf", 1, "v2"), BeforeDay(2));
        Assert.Equal(2, stage.Official!.Version);
        Assert.Equal("v2", stage.Official.File.StorageKey);
    }

    [Fact]
    public void CommentPublicationCannotPredateDraft()
    {
        var stage = Approve().Progress[0];
        stage.CommentOnProgress("Review", Day(2));
        Assert.Throws<InvalidOperationException>(() => stage.PublishComment(Day(1)));
        Assert.False(stage.IsPublished);
    }

    [Fact]
    public void FinalCannotPredatePublishedComments()
    {
        var thesis = WithComments();
        Assert.Throws<InvalidOperationException>(() => thesis.SubmitFinal("Early", _pdf, Day(2)));
        Assert.Empty(thesis.Reports);
    }

    [Fact]
    public void CustomPdfLimitAndExtensionAreEnforced()
    {
        var round = new ThesisRound("Small", "2026-2027", Dates(), maxPdfBytes: 2);
        var enrollment = round.Enroll(_student.Student, 0, Start);
        var quota = round.SetQuota(_supervisor, 1, Start);
        round.Open(Start);
        var thesis = enrollment.Register(quota, Start).Approve(Start);
        foreach (var stage in thesis.Progress)
        {
            stage.CommentOnProgress("OK", stage.SubmissionDeadline.At);
            stage.PublishComment(stage.SubmissionDeadline.At);
        }
        Assert.Throws<InvalidOperationException>(() => thesis.SubmitFinal("Large", _pdf, BeforeDay(4)));
        Assert.Throws<InvalidOperationException>(() => thesis.SubmitFinal("Wrong", new FileRef("a.txt", "application/pdf", 2, "a"), BeforeDay(4)));
        thesis.SubmitFinal("OK", new FileRef("a.pdf", "application/pdf", 2, "b"), BeforeDay(4));
        Assert.Single(thesis.Reports);
    }

    [Fact]
    public void ReviewLockedAfterPublication()
    {
        var review = Reviewed().Review!;
        Assert.Throws<InvalidOperationException>(() => review.Evaluate("Replacement", null, null, Day(4)));
        Assert.Throws<InvalidOperationException>(() => review.Publish(Day(4)));
        Assert.Equal("Ready", review.Evaluation!.Strengths);
    }

    [Fact]
    public void DuplicateRolesWithDistinctLecturersRejected()
    {
        var members = new CommitteeMember[]
        {
            new(_reviewer, CommitteeRole.Chair),
            new(_secretary, CommitteeRole.Secretary),
            new(_member, CommitteeRole.Secretary)
        };
        Assert.Throws<InvalidOperationException>(() => new Committee(_round, Day(4), Day(5), members));
    }

    [Fact]
    public void DisabledPanelMemberBlocksScheduling()
    {
        var thesis = Reviewed();
        var committee = Panel();
        _member.Disable();
        Assert.Throws<InvalidOperationException>(() => thesis.Schedule(committee, Day(4)));
        Assert.Null(thesis.Committee);
    }

    [Fact]
    public void DefenseScoreRejectsBeforeStartAndAcceptsAfterEnd()
    {
        var thesis = Reviewed();
        var panel = Panel();
        thesis.Schedule(panel, Day(4));
        var sheet = new DefenseScoreSheet(_member, 0);
        Assert.Throws<InvalidOperationException>(() => thesis.Result.Record(sheet, panel.Start.AddTicks(-1)));
        Assert.Null(sheet.ResultId);
        thesis.Result.Record(sheet, panel.End.AddTicks(1));
        Assert.Equal(thesis.Result.Id, sheet.ResultId);
    }

    [Fact]
    public void WrongExaminerCannotGrade()
    {
        var result = Reviewed().Result;
        Assert.Throws<InvalidOperationException>(() => result.Record(new SupervisorScore(_reviewer, 7), Day(4)));
        Assert.Throws<InvalidOperationException>(() => result.Record(new ReviewerScore(_supervisor, 8), Day(4)));
    }

    [Fact]
    public void PublicationCannotPredateLastScore()
    {
        var result = Graded();
        Assert.Throws<InvalidOperationException>(() => result.Publish(_admin, _weights, Day(4).AddHours(1)));
        Assert.False(result.IsPublished);
    }

    [Fact]
    public void RepublishingCannotReplaceWeights()
    {
        var result = Graded();
        var now = Day(4).AddHours(18);
        result.Publish(_admin, _weights, now);
        Assert.Throws<InvalidOperationException>(() => result.Publish(_admin, new ScoreWeights(1, 0, 0), now));
        Assert.Equal(7.9m, result.ReadPublished().Total);
    }

    [Fact]
    public void InvalidCorrectionsLeaveResultAndHistoryIntact()
    {
        var result = Graded();
        var now = Day(4).AddHours(18);
        result.Publish(_admin, _weights, now);
        Assert.Throws<InvalidOperationException>(() => result.Correct(_admin, ScoreType.Supervisor, _supervisor.Id, 10, "Late", now.AddTicks(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            result.Correct(_admin, ScoreType.Supervisor, _supervisor.Id, 11, "Error", now));
        Assert.Empty(result.History(_admin));
        Assert.Equal(9m, result.ReadPublished().Supervisor);
    }

    [Fact]
    public void DefenseCorrectionRecalculatesRoundedMeanAndTotal()
    {
        var result = Graded();
        var now = Day(4).AddHours(18);
        result.Publish(_admin, _weights, now);
        result.Correct(_admin, ScoreType.Defense, _member.Id, 9, "Review", now);
        Assert.Equal(new PublishedGrades(9, 7, 7.7m, 7.8m), result.ReadPublished());
        var log = Assert.Single(result.History(_admin));
        Assert.Equal(_member.Id, log.ExaminerId);
        Assert.Equal(10m, log.PreviousValue);
        Assert.Equal(9m, log.NewValue);
    }

    [Fact]
    public void DisabledParticipantCannotModifyProgress()
    {
        var stage = Approve().Progress[0];
        _student.Student.Disable();
        Assert.Throws<InvalidOperationException>(() => stage.Submit(_pdf, Day(1)));
        _supervisor.Disable();
        Assert.Throws<InvalidOperationException>(() => stage.CommentOnProgress("Draft", Day(1)));
        _supervisor.Activate();
        Assert.Null(stage.ReadComment(_supervisor));
        Assert.Empty(stage.Versions);
    }

    [Fact]
    public void RegistrationClosesAtDeadline()
    {
        Assert.Throws<InvalidOperationException>(() => _student.Register(_quota, Day(1)));
        Assert.Empty(_student.Requests);
    }

    [Theory]
    [InlineData(0, MilestoneType.FirstComment)]
    [InlineData(1, MilestoneType.SecondComment)]
    public void SubmissionClosesBeforeCommentWindowEnds(int index, MilestoneType commentType)
    {
        var stage = Approve().Progress[index];
        var deadline = stage.SubmissionDeadline.At;
        stage.Submit(_pdf, deadline.AddTicks(-1));
        Assert.Throws<InvalidOperationException>(() => stage.Submit(_pdf, deadline));
        Assert.Single(stage.Versions);
        stage.CommentOnProgress("Received", deadline);
        stage.PublishComment(_round.Date(commentType).AddTicks(-1));
        Assert.True(stage.IsPublished);
    }

    [Theory]
    [InlineData(0, MilestoneType.FirstComment)]
    [InlineData(1, MilestoneType.SecondComment)]
    public void CommentDeadlineLocksDraftAndPublication(int index, MilestoneType commentType)
    {
        var stage = Approve().Progress[index];
        var deadline = _round.Date(commentType);
        stage.CommentOnProgress("Draft", deadline.AddTicks(-1));
        Assert.Throws<InvalidOperationException>(() => stage.CommentOnProgress("Late", deadline));
        Assert.Throws<InvalidOperationException>(() => stage.PublishComment(deadline));
        Assert.False(stage.IsPublished);
        Assert.Equal("Draft", stage.ReadComment(_supervisor)!.Content);
    }

    [Fact]
    public void FinalDeadlineLocksTitleAndFile()
    {
        var thesis = WithComments();
        thesis.SubmitFinal("Original", _pdf, BeforeDay(4));
        Assert.Throws<InvalidOperationException>(() => thesis.SubmitFinal("Changed", _pdf, Day(4)));
        Assert.Equal("Original", Assert.Single(thesis.Reports).Title);
    }

    [Fact]
    public void ExistingStageUsesRescheduledDeadline()
    {
        var stage = Approve().Progress[0];
        var newTime = Day(2).AddHours(1);
        _round.Reschedule(MilestoneType.FirstProgress, newTime, Day(1));
        stage.Submit(_pdf, Day(2));
        Assert.Throws<InvalidOperationException>(() => stage.Submit(_pdf, newTime));
        Assert.Equal(newTime, stage.SubmissionDeadline.At);
    }

    [Fact]
    public void InvalidChangesDoNotOverwriteSchedule()
    {
        var original = _round.Milestones.ToArray();
        Assert.Throws<InvalidOperationException>(() =>
            _round.Reschedule(MilestoneType.FirstProgress, Day(2).AddHours(1), Day(2)));
        Assert.Throws<InvalidOperationException>(() =>
            _round.Reschedule(MilestoneType.FinalReport, Day(1), Day(2)));
        Assert.Throws<ArgumentException>(() =>
            _round.Reschedule(MilestoneType.ScoreEntry, _round.Date(MilestoneType.Defense), Day(1)));
        Assert.Throws<ArgumentException>(() =>
            _round.Reschedule(MilestoneType.PeerReview, _round.Date(MilestoneType.Publication), Day(1)));
        Assert.Equal(original, _round.Milestones);
    }

    [Theory]
    [InlineData(MilestoneType.FirstComment)]
    [InlineData(MilestoneType.SecondComment)]
    [InlineData(MilestoneType.PeerReview)]
    [InlineData(MilestoneType.Defense)]
    [InlineData(MilestoneType.ScoreEntry)]
    [InlineData(MilestoneType.Publication)]
    public void MissingSharedDeadlineRejected(MilestoneType missing)
    {
        Assert.Throws<ArgumentException>(() => new ThesisRound("Incomplete", "2026-2027", Dates().Where(m => m.Type != missing)));
    }

    [Fact]
    public void OnlySupervisorCanReadDraftUntilPublication()
    {
        var stage = Approve().Progress[0];
        stage.CommentOnProgress("Draft", Day(2));
        Assert.Null(stage.PublishedComment);
        Assert.Null(stage.ReadComment(_student.Student));
        Assert.Equal("Draft", stage.ReadComment(_supervisor)!.Content);
        Assert.Throws<UnauthorizedAccessException>(() => stage.ReadComment(_reviewer));
        stage.CommentOnProgress("Final", Day(2));
        stage.PublishComment(Day(2));
        Assert.Equal("Final", stage.ReadComment(_student.Student)!.Content);
    }

    [Fact]
    public void PublicationWithoutCommentDoesNotLockStage()
    {
        var stage = Approve().Progress[0];
        Assert.Throws<InvalidOperationException>(() => stage.PublishComment(Day(2)));
        Assert.Null(stage.PublishedAt);
        stage.CommentOnProgress("No report", Day(2));
        stage.PublishComment(Day(2));
        Assert.True(stage.IsPublished);
    }

    [Fact]
    public void ReviewerChatRequiresAssignmentAndCannotBeBackdated()
    {
        var thesis = WithComments();
        Assert.Throws<InvalidOperationException>(() => thesis.OpenReviewerChat(Day(3)));
        thesis.SubmitFinal("Title", _pdf, BeforeDay(4));
        thesis.ConfirmEligibility(Day(4));
        thesis.AssignReviewer(_reviewer, Day(4));
        Assert.Throws<InvalidOperationException>(() => thesis.OpenReviewerChat(BeforeDay(4)));
        Assert.Throws<InvalidOperationException>(() => thesis.OpenReviewerChat(Day(5)));
        Assert.Null(thesis.ReviewerChat);
    }

    [Fact]
    public void SupervisorAndReviewerChatsRemainPrivateAndSeparate()
    {
        var thesis = Reviewed(false);
        var reviewChat = thesis.OpenReviewerChat(Day(4));
        Assert.Same(reviewChat, thesis.OpenReviewerChat(Day(4)));
        thesis.Chat.Send(_supervisor, "Supervision", Day(4));
        reviewChat.Send(_reviewer, "Review", Day(4));
        Assert.Equal("Supervision", Assert.Single(thesis.Chat.Read(thesis.Student)).Body);
        Assert.Equal("Review", Assert.Single(reviewChat.Read(thesis.Student)).Body);
        Assert.Throws<UnauthorizedAccessException>(() => reviewChat.Read(_supervisor));
        Assert.Throws<UnauthorizedAccessException>(() => reviewChat.Read(_admin));
        Assert.Throws<UnauthorizedAccessException>(() => thesis.Chat.Read(_reviewer));
        Assert.Throws<UnauthorizedAccessException>(() => reviewChat.Send(_supervisor, "Private", Day(4)));
        Assert.Throws<InvalidOperationException>(() => reviewChat.Send(thesis.Student, "Late", Day(5)));
        Assert.Single(reviewChat.Read(_reviewer));
    }

    [Fact]
    public void OpeningRequiresCreditDataAndQuotaAndRespectsRegistrationWindow()
    {
        var round = new ThesisRound("New", "2026-2027", Dates());
        var entry = round.Enroll(_student.Student, null, Start);
        Assert.Equal(RoundStatus.Draft, round.StatusAt(Start));
        Assert.False(round.IsRegistrationOpen(Start));
        Assert.Throws<InvalidOperationException>(() => round.Open(Start));
        entry.UpdateCredits(0, Start);
        Assert.Throws<InvalidOperationException>(() => round.Open(Start));
        round.SetQuota(_supervisor, 1, Start);
        round.Open(Start);
        Assert.True(round.IsRegistrationOpen(Start));
        Assert.Throws<InvalidOperationException>(() => round.Open(Start));
        Assert.Equal(RoundStatus.Ended, round.StatusAt(Day(5)));
    }

    [Fact]
    public void MissingCreditsBlockRegistrationUntilCorrected()
    {
        var entry = _round.Enroll(_admin.CreateStudent("s2", "Student", "02"), null, Start);
        Assert.Equal(EligibilityStatus.MissingCredits, entry.Eligibility);
        Assert.Throws<InvalidOperationException>(() => entry.Register(_quota, Start));
        entry.UpdateCredits(0, Start);
        Assert.True(entry.IsEligible);
        Assert.Equal(RequestStatus.Pending, entry.Register(_quota, Start).Status);
    }

    [Fact]
    public void ChangedEligibilityCannotConsumeLastPlace()
    {
        var request = _student.Register(_quota, Start);
        _student.UpdateCredits(9, Start);
        Assert.Throws<InvalidOperationException>(() => request.Approve(Start));
        Assert.Equal(EligibilityStatus.ExcessCredits, _student.Eligibility);
        Assert.Equal(0, _quota.Accepted);
        Assert.Equal(RequestStatus.Pending, request.Status);
        _student.UpdateCredits(8, Start);
        Assert.Same(request.Approve(Start), _student.Thesis);
    }

    [Fact]
    public void QuotaChangesPreserveAcceptedCount()
    {
        Approve();
        Assert.Throws<InvalidOperationException>(() => _round.SetQuota(_supervisor, 0, Start));
        Assert.Equal(1, _quota.Capacity);
        Assert.Same(_quota, _round.SetQuota(_supervisor, 2, Start));
        Assert.Equal(1, Assert.Single(_round.Quotas).Accepted);
        Assert.True(_quota.HasRoom);
    }

    [Fact]
    public void InvalidCreditOrDuplicateEntryCannotReplaceEnrollment()
    {
        Assert.Throws<InvalidOperationException>(() => _round.Enroll(_student.Student, 0, Start));
        Assert.Throws<ArgumentOutOfRangeException>(() => _student.UpdateCredits(-1, Start));
        Assert.Equal(8, Assert.Single(_round.Enrollments).RemainingCredits);
    }

    [Fact]
    public void ClosedRoundLocksCreditsAndQuotas()
    {
        Assert.Throws<InvalidOperationException>(() => _student.UpdateCredits(9, Day(5)));
        Assert.Throws<InvalidOperationException>(() => _round.SetQuota(_supervisor, 2, Day(5)));
        Assert.True(_student.IsEligible);
        Assert.Equal(1, _quota.Capacity);
    }

    [Fact]
    public void ReviewDraftRequiresSomeContent()
    {
        var review = Reviewed(publish: false).Review!;
        Assert.Throws<ArgumentException>(() => review.Evaluate(" ", null, "", Day(4)));
        Assert.Equal("Ready", review.Evaluation!.Strengths);
    }

    [Fact]
    public void ReviewPartRejectsTooLongTextWithoutChangingDraft()
    {
        var review = Reviewed(publish: false).Review!;
        var text = new string('a', ReviewEvaluation.MaxPartLength + 1);
        Assert.Throws<ArgumentException>(() => review.Evaluate(text, "Gaps", "Why?", Day(4)));
        Assert.Equal("Ready", review.Evaluation!.Strengths);
    }

    [Fact]
    public void ReviewClosesAtPeerReviewDeadline()
    {
        var review = Reviewed(publish: false).Review!;
        var deadline = Day(4).AddMinutes(30);
        Assert.Throws<InvalidOperationException>(() => review.Evaluate("Late", "Gaps", "Why?", deadline));
        Assert.Throws<InvalidOperationException>(() => review.Publish(deadline));
        Assert.False(review.Evaluation!.IsPublished);
    }

    [Fact]
    public void SupervisorCanRejectDefenseWithReason()
    {
        var thesis = WithComments();
        thesis.SubmitFinal("Title", _pdf, BeforeDay(4));
        thesis.RejectEligibility("Chưa hoàn thành chương thực nghiệm", Day(4));
        Assert.Equal(ThesisStatus.NotEligible, thesis.Status);
        Assert.Equal("Chưa hoàn thành chương thực nghiệm", thesis.IneligibilityReason);
        Assert.Equal(Day(4), thesis.IneligibleAt);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void DefenseRejectionRequiresReason(string reason)
    {
        var thesis = WithComments();
        thesis.SubmitFinal("Title", _pdf, BeforeDay(4));
        Assert.Throws<ArgumentException>(() => thesis.RejectEligibility(reason, Day(4)));
        Assert.Equal(ThesisStatus.FinalSubmitted, thesis.Status);
    }

    [Fact]
    public void DefenseRejectionRequiresFinalReport()
    {
        var thesis = WithComments();
        Assert.Throws<InvalidOperationException>(() => thesis.RejectEligibility("Thiếu báo cáo", Day(4)));
    }

    [Fact]
    public void RejectedThesisCannotContinue()
    {
        var thesis = WithComments();
        thesis.SubmitFinal("Title", _pdf, BeforeDay(4));
        thesis.RejectEligibility("Chưa đạt", Day(4));
        Assert.Throws<InvalidOperationException>(() => thesis.ConfirmEligibility(Day(4)));
        Assert.Throws<InvalidOperationException>(() => thesis.AssignReviewer(_reviewer, Day(4)));
        Assert.Throws<InvalidOperationException>(() => thesis.SubmitFinal("New title", _pdf, BeforeDay(4)));
    }

    [Fact]
    public void DefenseRejectionAcceptsMaximumReasonLength()
    {
        var thesis = WithComments();
        thesis.SubmitFinal("Title", _pdf, BeforeDay(4));
        var reason = new string('a', Thesis.MaxIneligibilityReasonLength);
        thesis.RejectEligibility($"  {reason}  ", Day(4));
        Assert.Equal(ThesisStatus.NotEligible, thesis.Status);
        Assert.Equal(reason, thesis.IneligibilityReason);
    }

    [Fact]
    public void DefenseRejectionRejectsTooLongReasonWithoutChangingState()
    {
        var thesis = WithComments();
        thesis.SubmitFinal("Title", _pdf, BeforeDay(4));
        var reason = new string('a', Thesis.MaxIneligibilityReasonLength + 1);
        Assert.Throws<ArgumentException>(() => thesis.RejectEligibility(reason, Day(4)));
        Assert.Equal(ThesisStatus.FinalSubmitted, thesis.Status);
        Assert.Null(thesis.IneligibilityReason);
        Assert.Null(thesis.IneligibleAt);
    }
}
