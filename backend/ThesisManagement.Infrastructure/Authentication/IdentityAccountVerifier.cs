using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ThesisManagement.Application.Authentication;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using ThesisManagement.Infrastructure.Persistence;

namespace ThesisManagement.Infrastructure.Authentication;

public sealed class IdentityAccountVerifier(ThesisDbContext db, UserManager<IdentityAccount> manager,
    CampusEmailPolicy policy) : IAccountVerifier
{
    public async Task<VerifiedAccount?> VerifyAsync(string email, string password, CancellationToken cancellationToken)
    {
        if (!policy.Accepts(email)) return null;
        var normalized = manager.NormalizeEmail(email);

        // Tuần tự hóa số lần sai của cùng tài khoản, kể cả khi nhiều yêu cầu đến đồng thời.
        await using var transaction = await db.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.ReadCommitted, cancellationToken);
        var matches = await db.Users.FromSqlInterpolated(
            $"SELECT * FROM AspNetUsers WHERE NormalizedEmail = {normalized} FOR UPDATE")
            .ToListAsync(cancellationToken);
        var account = matches.SingleOrDefault();
        if (account is null || await manager.IsLockedOutAsync(account)) return null;

        var user = await db.DomainUsers.SingleOrDefaultAsync(x => x.Id == account.Id, cancellationToken);
        if (user is null || user.Status != AccountStatus.Active) return null;
        var valid = await manager.CheckPasswordAsync(account, password);
        var result = valid
            ? await manager.ResetAccessFailedCountAsync(account)
            : await manager.AccessFailedAsync(account);
        if (!result.Succeeded) return null;
        await transaction.CommitAsync(cancellationToken);
        return valid ? Describe(account, user) : null;
    }

    public async Task<VerifiedAccount?> FindActiveAsync(Guid userId, CancellationToken cancellationToken)
    {
        var pair = await (from identity in db.Users.AsNoTracking()
                          join user in db.DomainUsers.AsNoTracking() on identity.Id equals user.Id
                          where identity.Id == userId && user.Status == AccountStatus.Active
                          select new { Identity = identity, User = user }).SingleOrDefaultAsync(cancellationToken);
        if (pair is null || await manager.IsLockedOutAsync(pair.Identity)) return null;
        return Describe(pair.Identity, pair.User);
    }

    private VerifiedAccount? Describe(IdentityAccount account, User user)
    {
        if (account.Email is null || !policy.Accepts(account.Email) || string.IsNullOrEmpty(account.SecurityStamp))
            return null;
        var version = SHA256.HashData(Encoding.UTF8.GetBytes(account.SecurityStamp));
        return new VerifiedAccount(user, account.Email, Convert.ToHexString(version));
    }
}
