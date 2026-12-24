using Microsoft.AspNetCore.Identity;
using ThesisManagement.Domain.Entities;

namespace ThesisManagement.Infrastructure.Authentication;

public sealed class IdentityAccount : IdentityUser<Guid>
{
    private IdentityAccount() { }

    public IdentityAccount(User user, string email)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        Id = user.Id;
        Email = UserName = email.Trim();
        LockoutEnabled = true;
    }
}
