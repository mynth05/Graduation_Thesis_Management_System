using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ThesisManagement.Application.Progress;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using ThesisManagement.Infrastructure.Authentication;
using ThesisManagement.Infrastructure.Persistence;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace ThesisManagement.API;

// Dữ liệu mẫu chỉ dùng trên máy phát triển, chỉ chạy vào database demo riêng (tên kết thúc bằng _demo):
//   $env:ConnectionStrings__Thesis = "...;Database=gtms_demo;..."
//   $env:Seed__Password = "<mật khẩu tự chọn>"
//   dotnet run --project ThesisManagement.API --launch-profile https -- --seed-dev
// Tạo 1 quản trị, 2 giảng viên, 2 sinh viên và 1 đợt đang mở. Hai đồ án đã có nhận xét hai đợt
// và đã nộp báo cáo cuối bằng PDF thật, sẵn sàng để thử UC09.
// Chạy lại khi dữ liệu đã có: chỉ đổi mật khẩu các tài khoản mẫu sang Seed__Password.
internal static class DevelopmentSeed
{
    private const string AcademicYear = "2026-2027";

    private static readonly string[] Emails =
    [
        "admin@hust.edu.vn", "gv.huongdan@hust.edu.vn", "gv.khac@hust.edu.vn",
        "an.nv@sis.hust.edu.vn", "binh.tt@sis.hust.edu.vn"
    ];

    public static async Task RunAsync(IServiceProvider services, string password)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ThesisDbContext>();
        var accounts = scope.ServiceProvider.GetRequiredService<UserManager<IdentityAccount>>();
        var files = scope.ServiceProvider.GetRequiredService<IPrivateFiles>();

        var database = db.Database.GetDbConnection().Database;
        if (!database.EndsWith("_demo", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Chỉ seed vào database demo riêng, tên kết thúc bằng _demo.");

        // Mọi thay đổi nằm trong một giao dịch: lỗi giữa chừng thì không để lại dữ liệu dở dang.
        await using var transaction = await db.Database.BeginTransactionAsync();

        if (await accounts.FindByEmailAsync(Emails[0]) is not null)
        {
            foreach (var email in Emails)
            {
                if (await accounts.FindByEmailAsync(email) is not { } existing) continue;
                await accounts.RemovePasswordAsync(existing);
                Check(await accounts.AddPasswordAsync(existing, password));
            }
            await transaction.CommitAsync();
            Console.WriteLine("Dữ liệu mẫu đã có, đã đổi mật khẩu các tài khoản mẫu.");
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

        User[] users = [admin, supervisor, otherLecturer, first, second];
        foreach (var (user, email) in users.Zip(Emails))
        {
            Check(await accounts.CreateAsync(new IdentityAccount(user, email), password));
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
            // Lưu PDF thật qua kho tệp riêng để tải báo cáo được trên Swagger.
            await using var content = new MemoryStream(SamplePdf($"Bao cao cuoi {entry.Student.StudentCode}"));
            var file = await files.StageAsync(new Upload("bao-cao-cuoi.pdf", "application/pdf", content),
                round.MaxPdfBytes, pdfOnly: true, CancellationToken.None);
            thesis.SubmitFinal($"Đồ án của {entry.Student.FullName}", file, Day(-1));
        }

        db.Rounds.Add(round);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        Console.WriteLine($"Đã tạo dữ liệu mẫu. Mã đợt: {round.Id}");
        foreach (var (user, email) in users.Zip(Emails)) Console.WriteLine($"  {email,-28} {user.FullName}");
    }

    private static void Check(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));
    }

    // PDF một trang hợp lệ; font Helvetica chuẩn không có dấu tiếng Việt nên nội dung viết không dấu.
    private static byte[] SamplePdf(string text)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(PageSize.A4);
        page.AddText(text, 14, new PdfPoint(50, 780), font);
        return builder.Build();
    }
}