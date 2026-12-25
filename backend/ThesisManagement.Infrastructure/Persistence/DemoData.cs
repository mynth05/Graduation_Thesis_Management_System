using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MySql.Data.MySqlClient;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using ThesisManagement.Domain.ValueObjects;
using ThesisManagement.Infrastructure.Authentication;
using ThesisManagement.Application.Progress;

namespace ThesisManagement.Infrastructure.Persistence;

public static class DemoData
{
    public static async Task InitializeAsync(IServiceProvider services, string password)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ThesisDbContext>();
        var settings = new MySqlConnectionStringBuilder(db.Database.GetConnectionString());
        if (settings.Server != "127.0.0.1" || settings.Database != "gtms_demo" ||
            settings.UserID != "gtms_demo" || settings.Port == 3306 || password.Length < 16)
            throw new InvalidOperationException("Yêu cầu MySQL demo riêng trên loopback.");
        await db.Database.MigrateAsync();
        if (await db.DomainUsers.AnyAsync()) return;
        await using var tx = await db.Database.BeginTransactionAsync();
        var admin = new Admin("admin", "Quản trị khoa");
        var department = new Department("Khoa học máy tính");
        var lecturer = admin.CreateLecturer("lecturer", "Nguyễn Minh An", department);
        // Phản biện và hội đồng cần giảng viên khác người hướng dẫn.
        var reviewer = admin.CreateLecturer("reviewer", "Trần Thu Hà", department);
        var chair = admin.CreateLecturer("chair", "Phạm Quốc Bảo", department);
        var secretary = admin.CreateLecturer("secretary", "Đỗ Hải Yến", department);
        var mentor = admin.CreateLecturer("mentor", "Lê Hoàng Long", department);
        var student = admin.CreateStudent("student", "Lê Khánh Linh", "20260001");
        var defended = admin.CreateStudent("student2", "Vũ Đức Nam", "20260002");
        var graded = admin.CreateStudent("student3", "Hoàng Thu Trang", "20260003");
        var pending = admin.CreateStudent("student4", "Bùi Gia Huy", "20260004");
        var unfinished = admin.CreateStudent("student5", "Ngô Hải Đăng", "20260005");
        var users = new User[] { admin, lecturer, reviewer, chair, secretary, mentor, student, defended, graded, pending, unfinished };
        db.AddRange(users);
        foreach (var user in users.Skip(1)) db.Roster.Add(new RosterEntry(admin.Id, "2026-2027", user.Id));
        await db.SaveChangesAsync();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityAccount>>();
        foreach (var user in users)
        {
            var result = await manager.CreateAsync(new IdentityAccount(user, user.AccountName + "@campus.test"), password);
            if (!result.Succeeded) throw new InvalidOperationException("Không tạo được tài khoản demo.");
        }
        var now = DateTimeOffset.UtcNow;
        var round = new ThesisRound("Đồ án tốt nghiệp · Học kỳ I", "2026-2027", Enum.GetValues<MilestoneType>()
            .Select(type => new Milestone(type, now.AddDays((int)type * 7 - 2))));
        round.Enroll(student, 6, now);
        round.SetQuota(lecturer, 5, now);
        round.Open(now);
        db.Add(round);
        // Đợt đã bảo vệ xong, còn 3 ngày nhập điểm.
        await AddDefendedAsync(db, scope.ServiceProvider.GetRequiredService<IPrivateFiles>(), defended, mentor,
            reviewer, chair, secretary, "Đợt đang nhập điểm", now.AddDays(3));
        // Hai đợt đã hết hạn nhập điểm: một đợt đủ điểm chờ công bố, một đợt thiếu phiếu của thư ký.
        var files = scope.ServiceProvider.GetRequiredService<IPrivateFiles>();
        Grade(db, await AddDefendedAsync(db, files, graded, mentor, reviewer, chair, secretary,
            "Đợt chờ công bố", now.AddDays(-8)), secretary);
        Grade(db, await AddDefendedAsync(db, files, pending, mentor, reviewer, chair, secretary,
            "Đợt thiếu điểm", now.AddDays(-9)), null);
        // Đợt đã qua mốc công bố nhưng sinh viên dừng giữa chừng: thử kết thúc đồ án rồi lưu trữ.
        var stopped = new ThesisRound("Đợt có đồ án dở dang", "2026-2027", Enum.GetValues<MilestoneType>()
            .Select(type => new Milestone(type, now.AddDays(((int)type - (int)MilestoneType.RoundEnd) * 7 + 3))));
        var began = stopped.Date(MilestoneType.RegistrationStart);
        var entry = stopped.Enroll(unfinished, 6, began);
        var quota = stopped.SetQuota(mentor, 5, began);
        stopped.Open(began);
        entry.Register(quota, began).Approve(began);
        db.Add(stopped);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    // Nhập điểm ngay sau buổi bảo vệ; secretary là null thì để thiếu phiếu của thư ký.
    private static void Grade(ThesisDbContext db, Thesis thesis, Lecturer? secretary)
    {
        var at = thesis.Committee!.End.AddHours(1);
        var result = thesis.Result;
        result.Record(new SupervisorScore(thesis.Supervisor, 9), at);
        result.Record(new ReviewerScore(thesis.Review!.Reviewer, 8), at);
        foreach (var member in thesis.Committee.Members.Where(m => m.Role != CommitteeRole.Secretary || secretary is not null))
            result.Record(new DefenseScoreSheet(member.Lecturer, 8.5m, "Trình bày tốt."), at);
        db.Add(result);
    }

    // Các mốc cách nhau 7 ngày; đồ án đi đủ các bước đến khi bảo vệ xong, chưa có điểm.
    private static async Task<Thesis> AddDefendedAsync(ThesisDbContext db, IPrivateFiles files, Student student,
        Lecturer supervisor, Lecturer reviewer, Lecturer chair, Lecturer secretary, string name,
        DateTimeOffset scoreDeadline)
    {
        DateTimeOffset At(MilestoneType type) => scoreDeadline.AddDays(((int)type - (int)MilestoneType.ScoreEntry) * 7);
        var start = At(MilestoneType.RegistrationStart);
        var round = new ThesisRound(name, "2026-2027", Enum.GetValues<MilestoneType>()
            .Select(type => new Milestone(type, At(type))));
        var entry = round.Enroll(student, 6, start);
        var quota = round.SetQuota(supervisor, 5, start);
        round.Open(start);
        var thesis = entry.Register(quota, start).Approve(start);
        async Task<FileRef> PdfAsync(string fileName, int stageNumber)
        {
            using var content = new MemoryStream(await DemoReport.BuildAsync(student.FullName, supervisor.FullName, name, stageNumber));
            return await files.StageAsync(new Upload(fileName, "application/pdf", content), 10 * 1024 * 1024, true, default);
        }

        var number = 0;
        foreach (var stage in thesis.Progress.OrderBy(x => x.SubmissionDeadline.At))
        {
            number++;
            stage.Submit(await PdfAsync($"bao-cao-tien-do-{number}.pdf", number), "Hoàn thành các chức năng theo kế hoạch.",
                stage.SubmissionDeadline.At.AddDays(-1));
            stage.CommentOnProgress("Đúng tiến độ, cần bổ sung kiểm thử.", stage.SubmissionDeadline.At);
            stage.PublishComment(stage.SubmissionDeadline.At);
        }

        var file = await PdfAsync("bao-cao-cuoi.pdf", 0);
        var submitted = At(MilestoneType.FinalReport).AddDays(-1);
        thesis.SubmitFinal("Hệ thống quản lý thư viện số", file, submitted);
        thesis.ConfirmEligibility(submitted.AddHours(1));
        var assigned = submitted.AddHours(2);
        thesis.AssignReviewer(reviewer, assigned);
        db.Add(AccessGrant.ForReviewer(thesis, assigned));
        thesis.OpenReviewerChat(assigned);
        var reviewed = assigned.AddHours(1);
        thesis.Review!.Evaluate("Bố cục rõ ràng, có kiểm thử.", "Chưa đo hiệu năng.", "Vì sao chọn MySQL?", reviewed);
        thesis.Review.Publish(reviewed);
        var defense = At(MilestoneType.Defense);
        var committee = new Committee(round, defense, defense.AddHours(2),
        [
            new(chair, CommitteeRole.Chair), new(secretary, CommitteeRole.Secretary), new(reviewer, CommitteeRole.Member)
        ]);
        var scheduled = reviewed.AddHours(1);
        thesis.Schedule(committee, scheduled);
        foreach (var member in committee.Members) db.Add(AccessGrant.ForCommittee(thesis, member.Lecturer, scheduled));
        db.Add(round);
        return thesis;
    }
}
