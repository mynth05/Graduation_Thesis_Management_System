using ThesisManagement.Application.Authentication;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;

namespace ThesisManagement.API;

public sealed class RequestUser : ICurrentUser
{
    private VerifiedAccount? _account;
    private VerifiedAccount Account => _account ?? throw new UnauthorizedAccessException();
    public User User => Account.DomainUser;
    public UserProfile Profile => UserProfile.From(User, Account.Email);

    internal void Authenticate(VerifiedAccount account) => _account = account;
}
