using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MySql.Data.MySqlClient;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using ThesisManagement.Infrastructure.Authentication;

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
        var student = admin.CreateStudent("student", "Lê Khánh Linh", "20260001");
        var users = new User[] { admin, lecturer, reviewer, chair, secretary, student };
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
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }
}
