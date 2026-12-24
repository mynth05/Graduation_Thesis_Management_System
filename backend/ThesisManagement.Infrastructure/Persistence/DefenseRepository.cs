using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ThesisManagement.Application.Defense;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Infrastructure.Persistence;

// Một dòng nhật ký quyết định điều kiện bảo vệ (UC09).
internal sealed class DefenseJournalEntry
{
    private DefenseJournalEntry() { }

    public DefenseJournalEntry(DefenseEvent change)
    {
        ThesisId = change.ThesisId;
        ActorId = change.ActorId;
        Status = change.Status;
        At = change.At;
        Reason = change.Reason;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid ThesisId { get; private set; }
    public Guid ActorId { get; private set; }
    public ThesisStatus Status { get; private set; }
    public DateTimeOffset At { get; private set; }
    public string? Reason { get; private set; }
}

internal sealed class DefenseJournalMapping : IEntityTypeConfiguration<DefenseJournalEntry>
{
    public void Configure(EntityTypeBuilder<DefenseJournalEntry> b)
    {
        b.ToTable("DefenseJournal");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
        b.Property(x => x.Reason).HasMaxLength(1000);
        b.HasOne<Thesis>().WithMany().HasForeignKey(x => x.ThesisId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.ThesisId, x.At });
    }
}

public sealed class DefenseRepository(ThesisDbContext db) : IDefenseRepository, IDefenseJournal
{
    public void AddNotification(Notification notification) => db.Add(notification);
    public void AddEntry(DefenseEvent change) => db.Add(new DefenseJournalEntry(change));

    // Đồ án kèm sinh viên, giảng viên hướng dẫn, đợt (có các mốc) và các phiên bản báo cáo cuối.
    private IQueryable<Thesis> Theses => db.Set<Thesis>().AsSplitQuery()
        .Include(t => t.Student)
        .Include(t => t.Supervisor)
        .Include(t => t.Round)
        .Include(t => t.Reports);

    public async Task<IReadOnlyList<Thesis>> SupervisedAsync(Guid roundId, Guid lecturerId, CancellationToken token) =>
        await Theses.AsNoTrackingWithIdentityResolution()
            .Where(t => t.Round.Id == roundId && t.Supervisor.Id == lecturerId)
            .ToListAsync(token);

    public async Task<IReadOnlyList<Guid>> AdminsAsync(Guid thesisId, CancellationToken token)
    {
        var thesis = await db.Set<Thesis>().AsNoTracking().Where(t => t.Id == thesisId)
            .Select(t => new { StudentId = t.Student.Id, t.Round.AcademicYear })
            .SingleOrDefaultAsync(token) ?? throw new KeyNotFoundException();
        return await db.Roster
            .Where(r => r.UserId == thesis.StudentId && r.AcademicYear == thesis.AcademicYear)
            .Select(r => r.AdminId).Distinct().ToListAsync(token);
    }

    public async Task<DefenseCandidateDto> ChangeAsync(Guid thesisId, Guid lecturerId,
        Func<Thesis, DefenseCandidateDto> change, CancellationToken token)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        try
        {
            // Khóa cùng dòng Rounds như ProgressRepository (UC08): nộp lại và quyết định chạy tuần tự,
            // hai quyết định gửi cùng lúc cũng không ghi đè nhau.
            var roundId = await db.Set<Thesis>()
                .Where(t => t.Id == thesisId && t.Supervisor.Id == lecturerId)
                .Select(t => t.Round.Id).SingleOrDefaultAsync(token);
            if (roundId == Guid.Empty) throw new KeyNotFoundException();
            await db.Database.SqlQuery<Guid>($"SELECT Id FROM Rounds WHERE Id = {roundId} FOR UPDATE")
                .ToListAsync(token);
            // Đọc lại đồ án sau khi giữ khóa để thấy phiên bản báo cáo mới nhất.
            var thesis = await Theses.SingleOrDefaultAsync(t => t.Id == thesisId && t.Supervisor.Id == lecturerId, token)
                ?? throw new KeyNotFoundException();
            var result = change(thesis);
            // Đồ án, thông báo và nhật ký được lưu cùng một giao dịch.
            await db.SaveChangesAsync(token);
            await transaction.CommitAsync(token);
            return result;
        }
        catch
        {
            db.ChangeTracker.Clear();
            throw;
        }
    }
}
