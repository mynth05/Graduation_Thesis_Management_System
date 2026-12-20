using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using ThesisManagement.Application.Authentication;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Infrastructure.Authentication;
using ThesisManagement.Infrastructure.Persistence;

namespace ThesisManagement.IntegrationTests;

// Controller chỉ được nạp trong máy chủ kiểm thử.
[ApiController]
[Route("test/roles")]
public sealed class RoleProbeController(ICurrentUser current) : ControllerBase
{
    [Authorize(Policy = AccountRoles.AdminRole)]
    [HttpGet("Admin")]
    public IActionResult AdminOnly() => Ok(current.User.Id);

    [Authorize(Policy = AccountRoles.LecturerRole)]
    [HttpGet("Lecturer")]
    public IActionResult LecturerOnly() => Ok(current.User.Id);

    [Authorize(Policy = AccountRoles.StudentRole)]
    [HttpGet("Student")]
    public IActionResult StudentOnly() => Ok(current.User.Id);
}

public sealed partial class AuthenticationApiTests : IAsyncLifetime
{
    private MySqlDatabase? _database;
    private WebApplicationFactory<Program>? _factory;
    private HttpClient _client = null!;
    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);
    private readonly string _input = Convert.ToHexString(RandomNumberGenerator.GetBytes(20)) + "aA!1";
    private readonly Dictionary<string, Guid> _ids = [];

    public async Task InitializeAsync()
    {
        _database = await MySqlDatabase.CreateAsync();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:Thesis", _database.ConnectionString);
            builder.UseSetting("Rounds:DefaultCapacity", "3");
            builder.UseSetting("Authentication:MaxFailedAttempts", "3");
            builder.UseSetting("Authentication:AllowedEmailDomains:0", "campus.test");
            builder.UseSetting("Jwt:SigningKey", Convert.ToBase64String(_key));
            builder.ConfigureServices(services => services.AddControllers()
                .AddApplicationPart(typeof(RoleProbeController).Assembly));
        });
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ThesisDbContext>();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityAccount>>();
        var admin = new Admin("admin", "Quản trị");
        User[] users = [admin, admin.CreateStudent("s", "Sinh viên", "001"),
            admin.CreateLecturer("l", "Giảng viên", new Department("IT"))];
        db.AddRange(users);
        await db.SaveChangesAsync();
        foreach (var user in users)
        {
            var role = AccountRoles.For(user);
            _ids.Add(role, user.Id);
            Assert.True((await manager.CreateAsync(new IdentityAccount(user, role + "@campus.test"), _input)).Succeeded);
        }
    }

    public async Task DisposeAsync()
    {
        _client?.Dispose();
        if (_factory is not null) await _factory.DisposeAsync();
        if (_database is not null) await _database.DisposeAsync();
    }

    private async Task<LoginResponse> LoginAsync(string role)
    {
        _client.DefaultRequestHeaders.Authorization = null;
        using var response = await _client.PostAsJsonAsync("/api/auth/login",
            new { email = role + "@CAMPUS.TEST", password = _input });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(login);
        Assert.Equal(_ids[role], login.User.Id);
        Assert.Equal(role, login.User.Role);
        Assert.True(login.ExpiresAt > DateTimeOffset.UtcNow);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return login;
    }

    [MySqlFact]
    public async Task EachAccountCanOnlyUseItsOwnRoleAndCurrentUser()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/auth/me")).StatusCode);
        foreach (var role in _ids.Keys)
        {
            var login = await LoginAsync(role);
            Assert.Equal(login.User, await _client.GetFromJsonAsync<UserProfile>("/api/auth/me"));
            foreach (var target in _ids.Keys)
            {
                using var response = await _client.GetAsync("/test/roles/" + target);
                Assert.Equal(role == target ? HttpStatusCode.OK : HttpStatusCode.Forbidden, response.StatusCode);
                if (role == target) Assert.Equal(_ids[role], await response.Content.ReadFromJsonAsync<Guid>());
            }
        }
    }

    [MySqlFact]
    public async Task WrongCredentialsUseOneErrorAndLockoutInvalidatesIssuedToken()
    {
        var login = await LoginAsync("Student");
        var missing = await FailureAsync("missing@campus.test", _input);
        Assert.Equal(missing, await FailureAsync("Student@outside.test", _input));
        for (var i = 0; i < 3; i++)
            Assert.Equal(missing, await FailureAsync("Student@campus.test", Guid.NewGuid().ToString()));
        Assert.Equal(missing, await FailureAsync("Student@campus.test", _input));
        await RejectTokenAsync(login.AccessToken);
    }

    private async Task<string> FailureAsync(string email, string password)
    {
        using var response = await _client.PostAsJsonAsync("/api/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.NotNull(problem?.Title);
        Assert.DoesNotContain(email, problem.Title);
        return problem.Title;
    }

    [MySqlFact]
    public async Task DisabledDomainUserCannotLogInOrKeepUsingToken()
    {
        var login = await LoginAsync("Lecturer");
        await using var db = _database!.CreateContext();
        var user = await db.DomainUsers.FindAsync(login.User.Id);
        user!.Disable();
        await db.SaveChangesAsync();
        await RejectTokenAsync(login.AccessToken);
        await FailureAsync("Lecturer@campus.test", _input);
    }

    [MySqlFact]
    public async Task StampChangeRevokesOldSession()
    {
        var login = await LoginAsync("Admin");
        await using var scope = _factory!.Services.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityAccount>>();
        var account = await manager.FindByIdAsync(login.User.Id.ToString());
        Assert.True((await manager.UpdateSecurityStampAsync(account!)).Succeeded);
        await RejectTokenAsync(login.AccessToken);
        await LoginAsync("Admin");
    }

    [MySqlFact]
    public async Task ExpiredOrInvalidTokenIsRejected()
    {
        var login = await LoginAsync("Student");
        var handler = new JwtSecurityTokenHandler();
        var original = handler.ReadJwtToken(login.AccessToken);
        var now = DateTime.UtcNow;
        string Token(string issuer, string audience, DateTime expiry, byte[] key) =>
            handler.WriteToken(new JwtSecurityToken(issuer, audience, original.Claims.Where(c =>
                c.Type is "sub" or "role" or "ver"), now.AddMinutes(-10), expiry,
                new SigningCredentials(new SymmetricSecurityKey(key), SecurityAlgorithms.HmacSha256)));
        var audience = original.Audiences.Single();
        await RejectTokenAsync(Token(original.Issuer, audience, now.AddSeconds(-1), _key));
        await RejectTokenAsync(Token(original.Issuer, "other", now.AddMinutes(1), _key));
        await RejectTokenAsync(Token("other", audience, now.AddMinutes(1), _key));
        await RejectTokenAsync(Token(original.Issuer, audience, now.AddMinutes(1), RandomNumberGenerator.GetBytes(32)));
        await RejectTokenAsync("malformed");
    }

    private async Task RejectTokenAsync(string token)
    {
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [MySqlFact]
    public async Task OpenApiDescribesBearerAndAllowsAnonymousLogin()
    {
        using var document = await _client.GetFromJsonAsync<JsonDocument>("/openapi/v1.json");
        var root = document!.RootElement;
        Assert.Equal("bearer", root.GetProperty("components").GetProperty("securitySchemes")
            .GetProperty("Bearer").GetProperty("scheme").GetString());
        var paths = root.GetProperty("paths");
        Assert.False(paths.GetProperty("/api/auth/login").GetProperty("post").TryGetProperty("security", out _));
        Assert.True(paths.GetProperty("/api/auth/me").GetProperty("get").GetProperty("security")[0]
            .TryGetProperty("Bearer", out _));
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/swagger/index.html")).StatusCode);
    }
}
