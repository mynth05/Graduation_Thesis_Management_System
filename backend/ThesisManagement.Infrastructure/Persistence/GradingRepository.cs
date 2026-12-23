using ThesisManagement.Domain.ValueObjects;
using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ThesisManagement.Application.Grading;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Infrastructure.Persistence;

// Một dòng nhật ký nhập hoặc sửa điểm (UC14).
internal sealed class ScoreJournalEntry
{
    private ScoreJournalEntry() { }

    public ScoreJournalEntry(ScoreEvent change)
    {
        ThesisId = change.ThesisId;
        ExaminerId = change.ExaminerId;
        Type = change.Type;
        Previous = change.Previous;
        Value = change.Value;
        At = change.At;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid ThesisId { get; private set; }
    public Guid ExaminerId { get; private set; }
    public ScoreType Type { get; private set; }
    public decimal? Previous { get; private set; }
    public decimal Value { get; private set; }
    public DateTimeOffset At { get; private set; }
}

internal sealed class GradingMapping : IEntityTypeConfiguration<Result>, IEntityTypeConfiguration<Score>,
    IEntityTypeConfiguration<DefenseScoreSheet>, IEntityTypeConfiguration<ScoreJournalEntry>
{
    public void Configure(EntityTypeBuilder<Result> b)
    {
        b.ToTable("Results");
        b.Property(x => x.Id).ValueGeneratedNever();
        // Nối với đồ án qua khóa ngoại; Thesis.Result vẫn bỏ qua để các luồng khác không tạo Result rỗng.
        b.HasOne<Thesis>("_thesis").WithOne().HasForeignKey<Result>("ThesisId").IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Scores).WithOne().HasForeignKey(s => s.ResultId).OnDelete(DeleteBehavior.Restrict);
        b.Navigation(x => x.Scores).HasField("_scores").UsePropertyAccessMode(PropertyAccessMode.Field);
        // UC15: trọng số khóa lúc công bố, lưu cùng bảng Results.
        b.OwnsOne<ScoreWeights>("_weights", w =>
        {
            w.Property(x => x.Supervisor).HasColumnName("WeightSupervisor").HasPrecision(4, 3);
            w.Property(x => x.Reviewer).HasColumnName("WeightReviewer").HasPrecision(4, 3);
            w.Property(x => x.Defense).HasColumnName("WeightDefense").HasPrecision(4, 3);
        });
        // UC15 P2: lịch sử hiệu chỉnh sau công bố.
        b.OwnsMany<AuditLog>("_history", h =>
        {
            h.ToTable("ScoreCorrections");
            h.WithOwner().HasForeignKey(x => x.ResultId);
            h.Property<Guid>("Id").ValueGeneratedOnAdd();
            h.HasKey("Id");
            h.Property(x => x.Type).HasConversion<string>().HasMaxLength(16);
            h.Property(x => x.PreviousValue).HasPrecision(4, 1);
            h.Property(x => x.NewValue).HasPrecision(4, 1);
            h.Property(x => x.Reason).HasMaxLength(1000);
            h.HasOne<Admin>().WithMany().HasForeignKey(x => x.AdminId).OnDelete(DeleteBehavior.Restrict);
        });
    }

    public void Configure(EntityTypeBuilder<Score> b)
    {
        b.ToTable("Scores");
        b.Property(x => x.Id).ValueGeneratedNever();
        b.HasDiscriminator<string>("Kind")
            .HasValue<SupervisorScore>("Supervisor")
            .HasValue<ReviewerScore>("Reviewer")
            .HasValue<DefenseScoreSheet>("Defense");
        b.Property<string>("Kind").HasMaxLength(16);
        b.Property(x => x.Value).HasPrecision(4, 1);
        b.HasOne(x => x.Examiner).WithMany().HasForeignKey("ExaminerId").IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
        // Mỗi giảng viên một điểm cho mỗi loại trên một kết quả.
        b.HasIndex("ResultId", "Kind", "ExaminerId").IsUnique();
    }

    public void Configure(EntityTypeBuilder<DefenseScoreSheet> b) =>
        b.Property(x => x.Comment).HasMaxLength(DefenseScoreSheet.MaxCommentLength);

    public void Configure(EntityTypeBuilder<ScoreJournalEntry> b)
    {
        b.ToTable("ScoreJournal");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Previous).HasPrecision(4, 1);
        b.Property(x => x.Value).HasPrecision(4, 1);
        b.HasOne<Thesis>().WithMany().HasForeignKey(x => x.ThesisId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Lecturer>().WithMany().HasForeignKey(x => x.ExaminerId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.ThesisId, x.At });
    }
}

public sealed class GradingRepository(ThesisDbContext db) : IGradingRepository, IGradingJournal
{
    public void AddEntry(ScoreEvent change) => db.Add(new ScoreJournalEntry(change));

    private IQueryable<Thesis> Theses => db.Set<Thesis>()
        .Include(t => t.Student)
        .Include(t => t.Supervisor)
        .Include(t => t.Round)
        .Include(t => t.Reports)
        .Include(t => t.Review!).ThenInclude(r => r.Reviewer)
        .Include(t => t.Committee!).ThenInclude(c => c.Members).ThenInclude(m => m.Lecturer)
        .AsSplitQuery();

    private IQueryable<Result> Results => db.Set<Result>()
        .Include(r => r.Scores).ThenInclude(s => s.Examiner)
        .AsSplitQuery();

    // Chỉ đọc, không SaveChanges; dùng theo dõi để nối kết quả với đồ án qua khóa ngoại.
    public async Task<IReadOnlyList<GradingItem>> GradedByAsync(Guid lecturerId, CancellationToken token)
    {
        var theses = await Theses
            .Where(t => t.Supervisor.Id == lecturerId ||
                (t.Review != null && t.Review!.Reviewer.Id == lecturerId) ||
                (t.Committee != null && t.Committee!.Members.Any(m => m.Lecturer.Id == lecturerId)))
            .ToListAsync(token);
        var ids = theses.Select(t => t.Id).ToArray();
        var results = await Results.Where(r => ids.Contains(EF.Property<Guid>(r, "ThesisId"))).ToListAsync(token);
        var byThesis = results.ToDictionary(r => db.Entry(r).Property<Guid>("ThesisId").CurrentValue);
        return theses.Select(t => new GradingItem(t, byThesis.GetValueOrDefault(t.Id))).ToList();
    }

    public async Task<T> ChangeAsync<T>(Guid thesisId, Func<Thesis, Result, T> change, CancellationToken token)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        try
        {
            var roundId = await db.Set<Thesis>().Where(t => t.Id == thesisId).Select(t => t.Round.Id)
                .SingleOrDefaultAsync(token);
            if (roundId == Guid.Empty) throw new KeyNotFoundException();
            // Khóa cùng dòng Rounds như các UC khác để thứ tự khóa thống nhất.
            await db.Database.SqlQuery<Guid>($"SELECT Id FROM Rounds WHERE Id = {roundId} FOR UPDATE")
                .ToListAsync(token);
            var thesis = await Theses.SingleAsync(t => t.Id == thesisId, token);
            var result = await Results.SingleOrDefaultAsync(r => EF.Property<Guid>(r, "ThesisId") == thesisId, token);
            if (result is null)
            {
                // Lần nhập điểm đầu tiên: lưu Result của đồ án.
                result = thesis.Result;
                db.Add(result);
            }
            var value = change(thesis, result);
            // Điểm và nhật ký lưu cùng một giao dịch.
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