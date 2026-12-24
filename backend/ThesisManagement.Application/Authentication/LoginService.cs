using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Application.Authentication;

public sealed record UserProfile(Guid Id, string FullName, string Email, string Role)
{
    public static UserProfile From(User user, string email) =>
        new(user.Id, user.FullName, email, AccountRoles.For(user));
}

public sealed record LoginResponse(string AccessToken, DateTimeOffset ExpiresAt, UserProfile User);

public sealed record VerifiedAccount(User DomainUser, string Email, string SessionVersion);

public interface IAccountVerifier
{
    Task<VerifiedAccount?> VerifyAsync(string email, string password, CancellationToken cancellationToken);
    Task<VerifiedAccount?> FindActiveAsync(Guid userId, CancellationToken cancellationToken);
}

public interface IAccessTokenIssuer
{
    LoginResponse Issue(UserProfile user, string sessionVersion);
}

public sealed class LoginService(CampusEmailPolicy policy, IAccountVerifier verifier, IAccessTokenIssuer tokens)
{
    public async Task<LoginResponse?> LoginAsync(string? email, string? password, CancellationToken cancellationToken)
    {
        var normalized = email?.Trim();
        if (string.IsNullOrEmpty(normalized) || !policy.Accepts(normalized) || string.IsNullOrEmpty(password))
            return null;

        var account = await verifier.VerifyAsync(normalized, password, cancellationToken);
        if (account is null || account.DomainUser.Status != AccountStatus.Active) return null;
        return tokens.Issue(UserProfile.From(account.DomainUser, account.Email), account.SessionVersion);
    }
}
