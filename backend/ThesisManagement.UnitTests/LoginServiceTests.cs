using ThesisManagement.Application.Authentication;
using ThesisManagement.Domain.Entities;

namespace ThesisManagement.UnitTests;

public sealed class LoginServiceTests : IAccountVerifier, IAccessTokenIssuer
{
    private readonly Admin _user = new("admin", "Admin");
    private int _checks;
    private int _issued;
    private LoginService Service => new(new CampusEmailPolicy(["campus.test"]), this, this);

    [Theory]
    [InlineData(null, "x")]
    [InlineData("a@outside.test", "x")]
    [InlineData("a@campus.test", "")]
    public async Task InvalidInputNeverReachesStore(string? email, string? input)
    {
        Assert.Null(await Service.LoginAsync(email, input, default));
        Assert.Equal(0, _checks);
        Assert.Equal(0, _issued);
    }

    [Fact]
    public async Task DisabledUserCannotReceiveToken()
    {
        _user.Disable();
        Assert.Null(await Service.LoginAsync("a@campus.test", Guid.NewGuid().ToString(), default));
        Assert.Equal(1, _checks);
        Assert.Equal(0, _issued);
    }

    public Task<VerifiedAccount?> VerifyAsync(string email, string password, CancellationToken cancellationToken)
    {
        _checks++;
        return Task.FromResult<VerifiedAccount?>(new VerifiedAccount(_user, email, "version"));
    }

    public Task<VerifiedAccount?> FindActiveAsync(Guid id, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public LoginResponse Issue(UserProfile user, string sessionVersion)
    {
        _issued++;
        throw new InvalidOperationException("Không được cấp token cho yêu cầu này.");
    }
}
