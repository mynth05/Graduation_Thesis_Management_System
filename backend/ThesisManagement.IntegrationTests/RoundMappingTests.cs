using Microsoft.EntityFrameworkCore;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using ThesisManagement.Infrastructure.Persistence;

namespace ThesisManagement.IntegrationTests;

public sealed class RoundMappingTests
{
    [MySqlFact]
    public async Task MigrationPreservesRoundGraphAndEnforcesCreditConstraint()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var now = new DateTimeOffset(2026, 9, 1, 8, 0, 0, TimeSpan.FromHours(7));
        var admin = new Admin("admin", "Quản trị");
        var round = new ThesisRound("Đồ án tốt nghiệp", "2026-2027",
            Enum.GetValues<MilestoneType>().Select(type => new Milestone(type, now.AddDays((int)type))));
        var student = admin.CreateStudent("student", "Sinh viên", "001");
        var lecturer = admin.CreateLecturer("lecturer", "Giảng viên", new Department("Khoa"));
        round.Enroll(student, 8, now);
        round.SetQuota(lecturer, 3, now);
        round.Open(now);
        await using (var db = database.CreateContext())
        {
            db.AddRange(admin, round);
            db.Roster.Add(new RosterEntry(admin.Id, round.AcademicYear, student.Id));
            await db.SaveChangesAsync();
        }

        await using var read = database.CreateContext();
        Assert.Empty(await read.Database.GetPendingMigrationsAsync());
        var saved = await read.Rounds.AsSplitQuery()
            .Include(r => r.Enrollments).ThenInclude(e => e.Student)
            .Include(r => r.Quotas).ThenInclude(q => q.Lecturer).ThenInclude(l => l.Department)
            .SingleAsync();
        Assert.Equal(round.Name, saved.Name);
        Assert.Equal(now, saved.OpenedAt);
        Assert.Equal(TimeSpan.Zero, saved.Date(MilestoneType.RegistrationStart).Offset);
        Assert.Equal(round.Milestones, saved.Milestones);
        Assert.Equal("001", Assert.Single(saved.Enrollments).Student.StudentCode);
        Assert.Equal("Khoa", Assert.Single(saved.Quotas).Lecturer.Department.Name);
        var enrollment = saved.Enrollments.Single();
        read.Entry(enrollment).Property(e => e.RemainingCredits).CurrentValue = -1;
        await Assert.ThrowsAsync<DbUpdateException>(() => read.SaveChangesAsync());
    }
}
