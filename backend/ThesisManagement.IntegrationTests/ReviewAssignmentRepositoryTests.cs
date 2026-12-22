using Microsoft.EntityFrameworkCore;
using ThesisManagement.Application.PeerReview;
using ThesisManagement.Application.Progress;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using ThesisManagement.Domain.ValueObjects;
using ThesisManagement.Infrastructure.Persistence;

namespace ThesisManagement.IntegrationTests;

public sealed class ReviewAssignmentRepositoryTests
{
    private sealed record Actor(User User) : ICurrentUser;

    // Trả về chính tệp được yêu cầu để kiểm tra đúng báo cáo chính thức.
    private sealed class Files : IPrivateFiles
    {
        public Task<FileRef> StageAsync(Upload input, long limit, bool pdfOnly, CancellationToken token) =>
            throw new NotSupportedException();
        public Task<Download> ReadAsync(FileRef file, CancellationToken token) =>
            Task.FromResult(new Download(file, []));
    }

    [MySqlFact]
    public async Task AssignedReviewerCanReadDossierInNewContext()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var now = DateTimeOffset.UtcNow;
        var start = now.AddDays(-6).AddHours(-1);
        var admin = new Admin("a", "Admin");
        var department = new Department("IT");
        var supervisor = admin.CreateLecturer("gvhd", "Supervisor", department);
        var reviewer = admin.CreateLecturer("gvpb", "Reviewer", department);
        var outsider = admin.CreateLecturer("other", "Outsider", department);
        // Báo cáo cuối vừa hết hạn, hạn phản biện còn gần một ngày.
        var round = new ThesisRound("R", "2026", Enum.GetValues<MilestoneType>()
            .Select((type, i) => new Milestone(type, start.AddDays(i))));
        var quota = round.SetQuota(supervisor, 1, start);
        var student = admin.CreateStudent("sv", "Student", "001");
        var entry = round.Enroll(student, 8, start);
        round.Open(start);
        var thesis = entry.Register(quota, start).Approve(start);
        foreach (var stage in thesis.Progress)
        {
            stage.CommentOnProgress("Đạt yêu cầu", stage.SubmissionDeadline.At);
            stage.PublishComment(stage.SubmissionDeadline.At);
        }
        thesis.SubmitFinal("Đồ án", new FileRef("bao-cao.pdf", "application/pdf", 1024, "key"), now.AddHours(-2));
        thesis.ConfirmEligibility(now.AddHours(-1));

        // DbContext 1: tạo hồ sơ.
        await using (var db = database.CreateContext())
        {
            db.AddRange(admin, reviewer, outsider, round);
            db.Roster.AddRange(new RosterEntry(admin.Id, "2026", student.Id),
                new RosterEntry(admin.Id, "2026", reviewer.Id));
            await db.SaveChangesAsync();
        }

        // DbContext 2: phân công, chỉ có dữ liệu đọc lại từ MySQL.
        await using (var db = database.CreateContext())
        {
            var repository = new ReviewAssignmentRepository(db);
            var service = new ReviewAssignmentService(repository, new Actor(admin), TimeProvider.System,
                new ReviewerRooms(TimeProvider.System), new ReviewAccessService(new ReviewAccessRepository(db)),
                new ReviewAssignmentPublisher(
                    [new ReviewAssignmentAlerts(repository), new ReviewAssignmentAudit(repository)]));
            var result = await service.AssignAsync(thesis.Id, reviewer.Id, default);
            Assert.Equal(ThesisStatus.UnderReview, result.Status);
        }

        // DbContext 3: đúng phản biện đọc được, người ngoài bị từ chối.
        await using var check = database.CreateContext();
        ReviewDossierService Dossier(Lecturer lecturer) =>
            new(new ReviewAccessRepository(check), new Actor(lecturer), new Files());

        var dossier = await Dossier(reviewer).DossierAsync(thesis.Id, default);
        Assert.Equal(2, dossier.Comments.Count);
        Assert.Equal("bao-cao.pdf", dossier.FinalReport?.FileName);
        Assert.Equal("key", (await Dossier(reviewer).DownloadFinalAsync(thesis.Id, default)).File.StorageKey);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Dossier(outsider).DossierAsync(thesis.Id, default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Dossier(outsider).DownloadFinalAsync(thesis.Id, default));
    }
}
