using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MySql.Data.MySqlClient;
using ThesisManagement.Application.Catalog;
using ThesisManagement.Domain.Entities;

namespace ThesisManagement.Infrastructure.Persistence;

// Một dòng nhật ký danh mục (UC18). Giữ cả mã và tên vì mục có thể bị xóa sau đó.
internal sealed class CatalogJournalEntry
{
    private CatalogJournalEntry() { }

    public CatalogJournalEntry(CatalogEvent entry)
    {
        Kind = entry.Kind.ToString();
        ItemId = entry.ItemId;
        Code = entry.Code;
        Name = entry.Name;
        AdminId = entry.AdminId;
        Action = entry.Action.ToString();
        At = entry.At;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Kind { get; private set; } = null!;
    public Guid ItemId { get; private set; }
    public string? Code { get; private set; }
    public string Name { get; private set; } = null!;
    public Guid AdminId { get; private set; }
    public string Action { get; private set; } = null!;
    public DateTimeOffset At { get; private set; }
}

internal sealed class CatalogMapping : IEntityTypeConfiguration<Faculty>, IEntityTypeConfiguration<Department>,
    IEntityTypeConfiguration<CatalogJournalEntry>
{
    public void Configure(EntityTypeBuilder<Faculty> b)
    {
        b.ToTable("Faculties");
        ConfigureItem(b);
    }

    public void Configure(EntityTypeBuilder<Department> b)
    {
        ConfigureItem(b);
        b.HasOne(x => x.Faculty).WithMany().HasForeignKey("FacultyId").OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureItem<T>(EntityTypeBuilder<T> b) where T : CatalogItem
    {
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Code).HasMaxLength(32);
        b.HasIndex(x => x.Code).IsUnique();
        b.Property(x => x.Name).HasMaxLength(255);
    }

    public void Configure(EntityTypeBuilder<CatalogJournalEntry> b)
    {
        b.ToTable("CatalogJournal");
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Kind).HasMaxLength(32);
        b.Property(x => x.Code).HasMaxLength(32);
        b.Property(x => x.Name).HasMaxLength(255);
        b.Property(x => x.Action).HasMaxLength(32);
        b.HasOne<Admin>().WithMany().HasForeignKey(x => x.AdminId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.ItemId, x.At });
    }
}

public sealed class CatalogStore(ThesisDbContext db) : ICatalogStore, ICatalogWorkspace
{
    private IQueryable<CatalogItem> Items(CatalogKind kind) => kind == CatalogKind.Faculty
        ? db.Set<Faculty>()
        : db.Departments.Include(d => d.Faculty);

    public async Task<IReadOnlyList<CatalogDto>> ListAsync(CatalogKind kind, CancellationToken token)
    {
        var items = await Items(kind).AsNoTracking().OrderBy(i => i.Name).ToListAsync(token);
        return items.Select(CatalogDto.From).ToArray();
    }

    public async Task<T> ChangeAsync<T>(Func<ICatalogWorkspace, Task<T>> change, CancellationToken token)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        try
        {
            var result = await change(this);
            await db.SaveChangesAsync(token);
            await transaction.CommitAsync(token);
            return result;
        }
        catch (Exception ex)
        {
            db.ChangeTracker.Clear();
            // Hai quản trị thao tác cùng lúc: chỉ mục duy nhất và khóa ngoại trong DB chặn người đến sau.
            throw (ex as DbUpdateException)?.InnerException is MySqlException { Number: var number }
                ? number switch
                {
                    1062 => new CatalogException("Mã đã được sử dụng."),
                    1451 => new CatalogException("Mục đang được sử dụng, chỉ có thể chuyển sang Ngừng sử dụng."),
                    _ => ex
                }
                : ex;
        }
    }

    // Khóa dòng danh mục trước khi đọc: trạng thái ngừng sử dụng không đổi cho đến khi giao dịch kết thúc.
    public async Task<CatalogItem?> FindAsync(CatalogKind kind, Guid id, CancellationToken token)
    {
        var row = kind == CatalogKind.Faculty
            ? db.Database.SqlQuery<Guid>($"SELECT Id FROM Faculties WHERE Id = {id} FOR UPDATE")
            : db.Database.SqlQuery<Guid>($"SELECT Id FROM Departments WHERE Id = {id} FOR UPDATE");
        await row.ToListAsync(token);
        return await Items(kind).SingleOrDefaultAsync(i => i.Id == id, token);
    }

    public Task<bool> CodeTakenAsync(CatalogKind kind, string code, Guid? exceptId, CancellationToken token) =>
        Items(kind).AnyAsync(i => i.Code == code && i.Id != exceptId, token);

    public Task<bool> InUseAsync(CatalogItem item, CancellationToken token) => item is Faculty
        ? db.Departments.AnyAsync(d => d.Faculty!.Id == item.Id, token)
        : db.DomainUsers.AnyAsync(u => (u is Lecturer && ((Lecturer)u).Department.Id == item.Id) ||
            (u is Student && ((Student)u).Department!.Id == item.Id), token);

    public void Add(CatalogItem item) => db.Add(item);
    public void Remove(CatalogItem item) => db.Remove(item);
    public void Record(CatalogEvent entry) => db.Add(new CatalogJournalEntry(entry));
}