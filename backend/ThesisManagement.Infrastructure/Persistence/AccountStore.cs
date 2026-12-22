using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MySql.Data.MySqlClient;
using ThesisManagement.Application.Accounts;
using ThesisManagement.Application.Authentication;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Infrastructure.Authentication;

namespace ThesisManagement.Infrastructure.Persistence;

// Một dòng nhật ký quản lý tài khoản (UC17).
internal sealed class AccountJournalEntry
{
    private AccountJournalEntry() { }

    public AccountJournalEntry(AccountEvent entry)
    {
        AccountId = entry.AccountId;
        AdminId = entry.AdminId;
        Action = entry.Action.ToString();
        At = entry.At;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid AccountId { get; private set; }
    public Guid AdminId { get; private set; }
    public string Action { get; private set; } = null!;
    public DateTimeOffset At { get; private set; }
}

internal sealed class AccountJournalMapping : IEntityTypeConfiguration<AccountJournalEntry>
{
    public void Configure(EntityTypeBuilder<AccountJournalEntry> b)
    {
        b.ToTable("AccountJournal");
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Action).HasMaxLength(32);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Admin>().WithMany().HasForeignKey(x => x.AdminId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.AccountId, x.At });
    }
}

public sealed class AccountStore(ThesisDbContext db, UserManager<IdentityAccount> manager)
    : IAccountStore, IAccountWorkspace
{
    // Quản trị chỉ thấy tài khoản trong danh sách mình quản lý.
    private IQueryable<Guid> Managed(Guid adminId) =>
        db.Roster.Where(r => r.AdminId == adminId).Select(r => r.UserId);

    public async Task<IReadOnlyList<AccountDto>> ListAsync(Guid adminId, CancellationToken token)
    {
        var managed = Managed(adminId);
        var users = await db.DomainUsers.AsNoTracking()
            .Include(u => ((Lecturer)u).Department).Include(u => ((Student)u).Department)
            .Where(u => managed.Contains(u.Id)).OrderBy(u => u.AccountName).ToListAsync(token);
        var emails = await db.Users.AsNoTracking().Where(a => managed.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, a => a.Email!, token);
        return users.Select(u => AccountDto.From(u, emails.GetValueOrDefault(u.Id, ""))).ToArray();
    }

    public async Task<T> ChangeAsync<T>(Func<IAccountWorkspace, Task<T>> change, CancellationToken token)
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
            // Không dùng lại entity vừa thất bại, để dòng sau của tệp nhập không bị ảnh hưởng.
            db.ChangeTracker.Clear();
            // Hai quản trị cùng tạo một mã hoặc email: chỉ mục duy nhất trong DB chặn người đến sau.
            if (ex is DbUpdateException { InnerException: MySqlException { Number: 1062 } })
                throw new AccountException("Mã hoặc email đã được sử dụng.");
            throw;
        }
    }

    public async Task<ManagedAccount?> FindAsync(Guid accountId, Guid adminId, CancellationToken token)
    {
        var managed = Managed(adminId);
         var user = await db.DomainUsers
            .Include(u => ((Lecturer)u).Department).Include(u => ((Student)u).Department)
            .SingleOrDefaultAsync(u => u.Id == accountId && managed.Contains(u.Id), token);
        var identity = user is null ? null : await manager.FindByIdAsync(accountId.ToString());
        return user is null || identity is null ? null : new(user, identity.Email!);
    }

    public async Task<Department?> DepartmentAsync(Guid id, Guid? currentId, CancellationToken token)
    {
        // Khóa dòng bộ môn: không ai ngừng sử dụng được cho đến khi gán xong.
        await db.Database.SqlQuery<Guid>($"SELECT Id FROM Departments WHERE Id = {id} FOR UPDATE").ToListAsync(token);
        return await db.Departments.SingleOrDefaultAsync(d => d.Id == id && (!d.IsRetired || d.Id == currentId), token);
    }

    public async Task<Department?> DepartmentAsync(string codeOrName, CancellationToken token)
    {
        var active = db.Departments.Where(d => !d.IsRetired);
        var ids = await active.Where(d => d.Code == codeOrName).Select(d => d.Id).ToListAsync(token);
        if (ids.Count == 0)
            ids = await active.Where(d => d.Name == codeOrName).Select(d => d.Id).ToListAsync(token);
        if (ids.Count > 1) throw new AccountException("Có nhiều bộ môn trùng tên, hãy dùng mã bộ môn.");
        return ids.Count == 0 ? null : await DepartmentAsync(ids[0], null, token);
    }

    public Task<bool> CodeTakenAsync(string code, CancellationToken token) => db.DomainUsers.AnyAsync(u =>
        u.AccountName == code || (u is Student && ((Student)u).StudentCode == code), token);

    public Task<bool> EmailTakenAsync(string email, Guid? exceptId, CancellationToken token)
    {
        var normalized = manager.NormalizeEmail(email);
        return db.Users.AnyAsync(a => a.NormalizedEmail == normalized && a.Id != exceptId, token);
    }

    public async Task CreateAsync(User user, string email, string password, Guid adminId, string academicYear,
        CancellationToken token)
    {
        db.Add(user);
        // UC19 lấy sinh viên, giảng viên của đợt từ danh sách này.
        db.Roster.Add(new RosterEntry(adminId, academicYear, user.Id));
        await db.SaveChangesAsync(token);
        Require(await manager.CreateAsync(new IdentityAccount(user, email), password));
    }

    public async Task ChangeEmailAsync(Guid accountId, string email)
    {
        var account = await IdentityAsync(accountId);
        account.Email = account.UserName = email;
        // Kiểm tra, chuẩn hóa email và đổi phiên trong cùng một lệnh.
        Require(await manager.UpdateSecurityStampAsync(account));
    }

    public async Task ResetPasswordAsync(Guid accountId, string password)
    {
        var account = await IdentityAsync(accountId);
        Require(await manager.RemovePasswordAsync(account));
        Require(await manager.AddPasswordAsync(account, password));   // tự đổi SecurityStamp
        Require(await manager.ResetAccessFailedCountAsync(account));
        Require(await manager.SetLockoutEndDateAsync(account, null)); // bỏ khóa tạm do nhập sai
    }

    public async Task EndSessionsAsync(Guid accountId) =>
        Require(await manager.UpdateSecurityStampAsync(await IdentityAsync(accountId)));

    public void Record(AccountEvent entry) => db.Add(new AccountJournalEntry(entry));

    private async Task<IdentityAccount> IdentityAsync(Guid accountId) =>
        await manager.FindByIdAsync(accountId.ToString()) ?? throw new KeyNotFoundException();

    private static void Require(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new AccountException(string.Join(" ", result.Errors.Select(e => e.Description)));
    }
}