using Microsoft.AspNetCore.Identity;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using ThesisManagement.Domain.ValueObjects;
using ThesisManagement.Infrastructure.Authentication;
using ThesisManagement.Infrastructure.Persistence;

namespace ThesisManagement.API;

// Dữ liệu mẫu chỉ dùng trên máy phát triển, chạy bằng:
//   dotnet run --project ThesisManagement.API --launch-profile https -- --seed-dev
// Tạo 1 quản trị, 2 giảng viên, 2 sinh viên và 1 đợt đang mở. Hai đồ án đã có
// nhận xét hai đợt và đã nộp báo cáo cuối, sẵn sàng để thử UC09.
internal static class DevelopmentSeed
{
    public const string Password = "Demo@12345";
    private const string AcademicYear = "2026-2027";

    public static async Task RunAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ThesisDbContext>();
        var accounts = scope.ServiceProvider.GetRequiredService<UserManager<IdentityAccount>>();
        if (await accounts.FindByEmailAsync("admin@hust.edu.vn") is not null)
        {
            Console.WriteLine("Dữ liệu mẫu đã có, bỏ qua.");
            return;
        }

        var now = DateTimeOffset.UtcNow;
        DateTimeOffset Day(int offset) => now.AddDays(offset);

        var admin = new Admin("admin", "Quản trị mẫu");
        var department = new Department("Khoa học máy tính");
        var supervisor = admin.CreateLecturer("gv.huongdan", "Giảng viên hướng dẫn mẫu", department);
        var otherLecturer = admin.CreateLecturer("gv.khac", "Giảng viên khác mẫu", department);
        var first = admin.CreateStudent("sv.an", "Nguyễn Văn An", "20240001");
        var second = admin.CreateStudent("sv.binh", "Trần Thị Bình", "20240002");
        db.AddRange(department, admin, supervisor, otherLecturer, first, second);
        await db.SaveChangesAsync();

        (User User, string Email)[] logins =
        [
            (admin, "admin@hust.edu.vn"),
            (supervisor, "gv.huongdan@hust.edu.vn"),
            (otherLecturer, "gv.khac@hust.edu.vn"),
            (first, "an.nv@sis.hust.edu.vn"),
            (second, "binh.tt@sis.hust.edu.vn")
        ];
        foreach (var (user, email) in logins)
        {
            var created = await accounts.CreateAsync(new IdentityAccount(user, email), Password);
            if (!created.Succeeded)
                throw new InvalidOperationException(string.Join("; ", created.Errors.Select(e => e.Description)));
            if (user is not Admin) db.Roster.Add(new RosterEntry(admin.Id, AcademicYear, user.Id));
        }

        // Lịch đặt quanh thời điểm chạy: đăng ký và hai đợt tiến độ đã qua, hạn nộp báo cáo cuối còn 7 ngày.
        var round = new ThesisRound("Đợt mẫu 2026.1", AcademicYear,
        [
            new(MilestoneType.RegistrationStart, Day(-20)),
            new(MilestoneType.RegistrationEnd, Day(-15)),
            new(MilestoneType.FirstProgress, Day(-12)),
            new(MilestoneType.FirstComment, Day(-10)),
            new(MilestoneType.SecondProgress, Day(-8)),
            new(MilestoneType.SecondComment, Day(-6)),
            new(MilestoneType.FinalReport, Day(7)),
            new(MilestoneType.PeerReview, Day(14)),
            new(MilestoneType.Defense, Day(21)),
            new(MilestoneType.ScoreEntry, Day(28)),
            new(MilestoneType.Publication, Day(30)),
            new(MilestoneType.RoundEnd, Day(60))
        ]);
        var quota = round.SetQuota(supervisor, 3, Day(-21));
        round.SetQuota(otherLecturer, 3, Day(-21));
        StudentRound[] entries = [round.Enroll(first, 4, Day(-21)), round.Enroll(second, 6, Day(-21))];
        round.Open(Day(-21));

        foreach (var entry in entries)
        {
            var thesis = entry.Register(quota, Day(-19), "Em xin đăng ký thầy hướng dẫn.").Approve(Day(-19));
            DateTimeOffset[] commentTimes = [Day(-11), Day(-7)];
            foreach (var (stage, at) in thesis.Progress.Zip(commentTimes))
            {
                stage.CommentOnProgress("Tiến độ đạt yêu cầu.", at);
                stage.PublishComment(at);
            }
            thesis.SubmitFinal($"Đồ án của {entry.Student.FullName}",
                new FileRef("bao-cao-cuoi.pdf", "application/pdf", 2_000_000, $"dev/{entry.Student.StudentCode}.pdf"),
                Day(-1));
        }

        db.Rounds.Add(round);
        await db.SaveChangesAsync();

        Console.WriteLine($"Đã tạo dữ liệu mẫu. Mã đợt: {round.Id}");
        Console.WriteLine($"Mật khẩu mọi tài khoản: {Password}");
        foreach (var (user, email) in logins) Console.WriteLine($"  {email,-28} {user.FullName}");
    }
}
