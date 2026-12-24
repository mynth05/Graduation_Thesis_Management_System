using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ThesisManagement.Application.Results;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Infrastructure.Persistence;

// Một dòng nhật ký công bố hoặc hiệu chỉnh kết quả (UC15).
internal sealed class ResultJournalEntry
{
    private ResultJournalEntry() { }

    public ResultJournalEntry(ResultEvent change)
    {
        ThesisId = change.ThesisId;
        AdminId = change.AdminId;
        Action = change.Action.ToString();
        PreviousTotal = change.PreviousTotal;
        Total = change.Total;
        At = change.At;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid ThesisId { get; private set; }
    public Guid AdminId { get; private set; }
    public string Action { get; private set; } = null!;
    public decimal? PreviousTotal { get; private set; }
    public decimal Total { get; private set; }
    public DateTimeOffset At { get; private set; }
}

internal sealed class ResultJournalMapping : IEntityTypeConfiguration<ResultJournalEntry>
{
    public void Configure(EntityTypeBuilder<ResultJournalEntry> b)
    {
        b.ToTable("ResultJournal");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Action).HasMaxLength(16);
        b.Property(x => x.PreviousTotal).HasPrecision(4, 1);
        b.Property(x => x.Total).HasPrecision(4, 1);
        b.HasOne<Thesis>().WithMany().HasForeignKey(x => x.ThesisId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Admin>().WithMany().HasForeignKey(x => x.AdminId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.ThesisId, x.At });
    }
}

public sealed class ResultRepository(ThesisDbContext db) : IResultRepository, IResultJournal
{
    public void AddNotification(Notification notification) => db.Add(notification);
    public void AddEntry(ResultEvent change) => db.Add(new ResultJournalEntry(change));
    public void AddEntry(RoundChange change)
    {
        // Đợt thay đổi thì tăng Revision như các thao tác khác trên đợt.
        var revision = db.Entry(db.Rounds.Local.Single(r => r.Id == change.RoundId)).Property<long>("Revision");
        revision.CurrentValue = checked(revision.CurrentValue + 1);
        db.RoundChanges.Add(change);
    }

    private IQueryable<Thesis> Theses => db.Set<Thesis>()
        .Include(t => t.Student)
        .Include(t => t.Supervisor)
        .Include(t => t.Round)
        .Include(t => t.Review!).ThenInclude(r => r.Reviewer)
        .Include(t => t.Committee!).ThenInclude(c => c.Members).ThenInclude(m => m.Lecturer)
        .AsSplitQuery();

    private IQueryable<Result> Results => db.Set<Result>()
        .Include(r => r.Scores).ThenInclude(s => s.Examiner)
        .AsSplitQuery();

    // Nạp có theo dõi để Result nối với đồ án qua khóa ngoại; đồ án chưa có điểm dùng Result rỗng, không lưu.
    private async Task<IReadOnlyList<ResultItem>> WithResultsAsync(IQueryable<Thesis> query, CancellationToken token)
    {
        var theses = await query.ToListAsync(token);
        var ids = theses.Select(t => t.Id).ToArray();
        var results = await Results.Where(r => ids.Contains(EF.Property<Guid>(r, "ThesisId"))).ToListAsync(token);
        var byThesis = results.ToDictionary(r => db.Entry(r).Property<Guid>("ThesisId").CurrentValue);
        return theses.Select(t => new ResultItem(t, byThesis.GetValueOrDefault(t.Id) ?? t.Result)).ToList();
    }

    private async Task<IQueryable<Thesis>> RoundQueryAsync(Guid roundId, Guid adminId, Guid? committeeId,
        CancellationToken token)
    {
        var year = await db.Rounds.Where(r => r.Id == roundId).Select(r => r.AcademicYear)
            .SingleOrDefaultAsync(token) ?? throw new KeyNotFoundException();
        var managed = db.Roster.Where(r => r.AdminId == adminId && r.AcademicYear == year).Select(r => r.UserId);
        return Theses.Where(t => t.Round.Id == roundId && managed.Contains(t.Student.Id) &&
            (EF.Property<ThesisStatus>(t, "_status") == ThesisStatus.Scheduled ||
             EF.Property<ThesisStatus>(t, "_status") == ThesisStatus.Published) &&
            (committeeId == null || EF.Property<Guid?>(t, "CommitteeId") == committeeId));
    }

    public async Task<bool> ManagesRoundAsync(Guid roundId, Guid adminId, CancellationToken token)
    {
        var year = await db.Rounds.Where(r => r.Id == roundId).Select(r => r.AcademicYear)
            .SingleOrDefaultAsync(token) ?? throw new KeyNotFoundException();
        var managed = db.Roster.Where(r => r.AdminId == adminId && r.AcademicYear == year).Select(r => r.UserId);
        return !await db.Set<Thesis>().AnyAsync(
            t => t.Round.Id == roundId && !managed.Contains(t.Student.Id), token);
    }

    public async Task<IReadOnlyList<ResultItem>> RoundAsync(Guid roundId, Guid adminId, Guid? committeeId,
        CancellationToken token) =>
        await WithResultsAsync(await RoundQueryAsync(roundId, adminId, committeeId, token), token);

    public async Task<IReadOnlyList<ResultItem>> PublishedForStudentAsync(Guid studentId, CancellationToken token) =>
        await WithResultsAsync(Theses.Where(t => t.Student.Id == studentId &&
            EF.Property<ThesisStatus>(t, "_status") == ThesisStatus.Published), token);

    public async Task<T> ChangeAsync<T>(Guid roundId, Guid adminId, Guid? committeeId,
        Func<IReadOnlyList<ResultItem>, T> change, CancellationToken token)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        try
        {
            // Khóa cùng dòng Rounds như các UC khác: không công bố trong lúc đang nhập hoặc sửa điểm.
            await db.Database.SqlQuery<Guid>($"SELECT Id FROM Rounds WHERE Id = {roundId} FOR UPDATE")
                .ToListAsync(token);
            var items = await WithResultsAsync(await RoundQueryAsync(roundId, adminId, committeeId, token), token);
            var value = change(items);
            // Kết quả, trạng thái đồ án, thông báo và nhật ký lưu cùng một giao dịch.
            await db.SaveChangesAsync(token);
            await transaction.CommitAsync(token);
            return value;
        }
        catch
        {
            db.ChangeTracker.Clear();
            throw;
        }
    }
}