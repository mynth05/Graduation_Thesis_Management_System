using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ThesisManagement.Application.Committees;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Infrastructure.Persistence;

// Một dòng nhật ký lập hoặc sửa hội đồng (UC13).
internal sealed class CommitteeJournalEntry
{
    private CommitteeJournalEntry() { }

    public CommitteeJournalEntry(CommitteeEvent change)
    {
        CommitteeId = change.CommitteeId;
        AdminId = change.AdminId;
        Action = change.Action.ToString();
        Members = string.Join(",", change.MemberIds);
        At = change.At;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CommitteeId { get; private set; }
    public Guid AdminId { get; private set; }
    public string Action { get; private set; } = null!;
    public string Members { get; private set; } = null!;
    public DateTimeOffset At { get; private set; }
}

internal sealed class CommitteeMapping : IEntityTypeConfiguration<Committee>,
    IEntityTypeConfiguration<CommitteeJournalEntry>
{
    public void Configure(EntityTypeBuilder<Committee> b)
    {
        b.ToTable("Committees");
        b.Property(x => x.Id).ValueGeneratedNever();
        b.HasOne(x => x.Round).WithMany().HasForeignKey("RoundId").IsRequired().OnDelete(DeleteBehavior.Restrict);
        // Mỗi vai trò một dòng; sửa thành viên cập nhật tại chỗ theo vai trò (N5).
        b.OwnsMany(x => x.Members, m =>
        {
            m.ToTable("CommitteeMembers");
            m.WithOwner().HasForeignKey("CommitteeId");
            m.Property(x => x.Role).HasConversion<string>().HasMaxLength(16);
            m.HasKey("CommitteeId", nameof(CommitteeMember.Role));
            m.HasOne(x => x.Lecturer).WithMany().HasForeignKey("LecturerId").IsRequired()
                .OnDelete(DeleteBehavior.Restrict);
        });
        b.Navigation(x => x.Members).HasField("_members").UsePropertyAccessMode(PropertyAccessMode.Field);
        b.HasIndex(x => new { x.Start, x.End });
    }

    public void Configure(EntityTypeBuilder<CommitteeJournalEntry> b)
    {
        b.ToTable("CommitteeJournal");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Action).HasMaxLength(32);
        b.Property(x => x.Members).HasMaxLength(120);
        b.HasOne<Committee>().WithMany().HasForeignKey(x => x.CommitteeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Admin>().WithMany().HasForeignKey(x => x.AdminId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CommitteeId, x.At });
    }
}

public sealed class CommitteeRepository(ThesisDbContext db) : ICommitteeRepository, ICommitteeJournal
{
    private ThesisDbContext Context => db;
    public void AddNotification(Notification notification) => db.Add(notification);
    public void AddEntry(CommitteeEvent change) => db.Add(new CommitteeJournalEntry(change));

    private IQueryable<Guid> Managed(Guid adminId, string academicYear) =>
        db.Roster.Where(r => r.AdminId == adminId && r.AcademicYear == academicYear).Select(r => r.UserId);

    private IQueryable<Thesis> Theses => db.Set<Thesis>()
        .Include(t => t.Student)
        .Include(t => t.Supervisor)
        .Include(t => t.Round)
        .Include(t => t.Review!).ThenInclude(r => r.Reviewer)
        .Include(t => t.Review!).ThenInclude(r => r.Evaluation)
        .Include(t => t.Committee!).ThenInclude(c => c.Members).ThenInclude(m => m.Lecturer)
        .AsSplitQuery();

    private IQueryable<Committee> Committees => db.Set<Committee>()
        .Include(c => c.Round)
        .Include(c => c.Members).ThenInclude(m => m.Lecturer)
        .AsSplitQuery();

    public async Task<IReadOnlyList<Thesis>> UnderReviewAsync(Guid roundId, Guid adminId, CancellationToken token)
    {
        var year = await db.Rounds.Where(r => r.Id == roundId).Select(r => r.AcademicYear)
            .SingleOrDefaultAsync(token) ?? throw new KeyNotFoundException();
        var managed = Managed(adminId, year);
        return await Theses.AsNoTrackingWithIdentityResolution()
            .Where(t => t.Round.Id == roundId && managed.Contains(t.Student.Id) &&
                EF.Property<ThesisStatus>(t, "_status") == ThesisStatus.UnderReview)
            .ToListAsync(token);
    }

    // Chỉ người lập hội đồng, hoặc quản trị quản lý toàn bộ sinh viên của hội đồng, được sửa.
    private IQueryable<Committee> Editable(Guid roundId, Guid adminId, IQueryable<Guid> managed) =>
        Committees.Where(c => c.Round.Id == roundId &&
            (db.Set<CommitteeJournalEntry>().Any(j => j.CommitteeId == c.Id && j.AdminId == adminId &&
                 j.Action == nameof(CommitteeAction.Created)) ||
             !db.Set<Thesis>().Any(t => EF.Property<Guid?>(t, "CommitteeId") == c.Id &&
                 !managed.Contains(t.Student.Id))));

    public async Task<IReadOnlyList<Thesis>> ScheduledAsync(Guid roundId, Guid adminId, CancellationToken token)
    {
        var year = await db.Rounds.Where(r => r.Id == roundId).Select(r => r.AcademicYear)
            .SingleOrDefaultAsync(token) ?? throw new KeyNotFoundException();
        var ids = await Editable(roundId, adminId, Managed(adminId, year)).Select(c => (Guid?)c.Id)
            .ToListAsync(token);
        return await Theses.AsNoTrackingWithIdentityResolution()
            .Where(t => ids.Contains(EF.Property<Guid?>(t, "CommitteeId"))).ToListAsync(token);
    }

    public async Task<T> ChangeAsync<T>(Guid roundId, Guid adminId, Func<ICommitteeWorkspace, Task<T>> change,
        CancellationToken token)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        try
        {
            // Khóa đợt như UC08, UC09, UC12: hai quản trị không xếp hội đồng chồng nhau cùng lúc.
            await db.Database.SqlQuery<Guid>($"SELECT Id FROM Rounds WHERE Id = {roundId} FOR UPDATE")
                .ToListAsync(token);
            var round = await db.Rounds.SingleOrDefaultAsync(r => r.Id == roundId, token)
                ?? throw new KeyNotFoundException();
            var result = await change(new Workspace(this, round, adminId,
                Managed(adminId, round.AcademicYear)));
            // Hội đồng, lịch đồ án, quyền xem, thông báo và nhật ký lưu cùng một giao dịch.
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

    private sealed class Workspace(CommitteeRepository repository, ThesisRound round, Guid adminId,
        IQueryable<Guid> managed) : ICommitteeWorkspace
    {
        private ThesisDbContext Db => repository.Context;
        public ThesisRound Round => round;

        public async Task<IReadOnlyList<Lecturer>> LecturersAsync(Guid[] ids, CancellationToken token)
        {
            // Khóa giảng viên theo thứ tự Id: hai đợt không cùng xếp một người vào khung giờ trùng nhau.
            foreach (var id in ids.Order())
                await Db.Database.SqlQuery<Guid>($"SELECT Id FROM Users WHERE Id = {id} FOR UPDATE")
                    .ToListAsync(token);
            return await Db.DomainUsers.OfType<Lecturer>()
                .Where(l => ids.Contains(l.Id) && managed.Contains(l.Id)).ToListAsync(token);
        }

        public async Task<IReadOnlyList<Thesis>> ThesesAsync(Guid[] ids, CancellationToken token) =>
            await repository.Theses
                .Where(t => ids.Contains(t.Id) && t.Round.Id == round.Id && managed.Contains(t.Student.Id))
                .ToListAsync(token);

        public async Task<Committee?> CommitteeAsync(Guid committeeId, CancellationToken token) =>
            await repository.Editable(round.Id, adminId, managed).SingleOrDefaultAsync(c => c.Id == committeeId, token);

        public async Task<IReadOnlyList<Thesis>> ScheduledAsync(Guid committeeId, CancellationToken token) =>
            await repository.Theses.Where(t => EF.Property<Guid?>(t, "CommitteeId") == committeeId)
                .ToListAsync(token);

        public async Task<IReadOnlyList<Committee>> OverlappingAsync(DateTimeOffset start, DateTimeOffset end,
            CancellationToken token) =>
            await repository.Committees.Where(c => c.Start < end && start < c.End).ToListAsync(token);

        public async Task<IReadOnlyList<AccessGrant>> CommitteeGrantsAsync(Guid[] thesisIds, CancellationToken token) =>
            await Db.Set<AccessGrant>().Where(g => thesisIds.Contains(g.ThesisId) &&
                g.Scope == AccessScope.Committee && g.RevokedAt == null).ToListAsync(token);

        public void Add(Committee committee) => Db.Add(committee);
        public void Add(AccessGrant grant) => Db.Add(grant);
    }
}