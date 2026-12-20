using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;
using ThesisManagement.Application.Authentication;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Infrastructure.Authentication;

namespace ThesisManagement.API.Authentication;

internal sealed class JwtAccessTokens : IAccessTokenIssuer
{
    private readonly string _issuer;
    private readonly string _audience;
    private readonly TimeSpan _lifetime;
    private readonly SymmetricSecurityKey _key;
    private readonly TimeProvider _clock;

    public JwtAccessTokens(IConfiguration configuration, TimeProvider clock)
    {
        _clock = clock;
        _issuer = Required(configuration, "Jwt:Issuer");
        _audience = Required(configuration, "Jwt:Audience");
        var minutes = configuration.GetValue<int>("Jwt:LifetimeMinutes");
        if (minutes is < 1 or > 60)
            throw new InvalidOperationException("Thời hạn JWT phải từ 1 đến 60 phút.");
        _lifetime = TimeSpan.FromMinutes(minutes);
        var bytes = Convert.FromBase64String(Required(configuration, "Jwt:SigningKey"));
        if (bytes.Length < 32) throw new InvalidOperationException("Khóa JWT cần tối thiểu 32 byte ngẫu nhiên.");
        _key = new SymmetricSecurityKey(bytes);
    }

    private static string Required(IConfiguration configuration, string name) =>
        !string.IsNullOrWhiteSpace(configuration[name]) ? configuration[name]!
            : throw new InvalidOperationException($"Thiếu cấu hình {name}.");

    public LoginResponse Issue(UserProfile user, string sessionVersion)
    {
        var now = _clock.GetUtcNow();
        var expires = now.Add(_lifetime);
        var jwt = new JwtSecurityToken(_issuer, _audience,
        [
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new Claim("role", user.Role),
            new Claim("ver", sessionVersion)
        ], now.UtcDateTime, expires.UtcDateTime, new SigningCredentials(_key, SecurityAlgorithms.HmacSha256));
        return new LoginResponse(new JwtSecurityTokenHandler().WriteToken(jwt),
            DateTimeOffset.FromUnixTimeSeconds(expires.ToUnixTimeSeconds()), user);
    }

    public void Configure(JwtBearerOptions options)
    {
        options.MapInboundClaims = false;
        options.IncludeErrorDetails = false;
        options.SaveToken = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            RequireSignedTokens = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = _key,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ValidateIssuer = true,
            ValidIssuer = _issuer,
            ValidateAudience = true,
            ValidAudience = _audience,
            IgnoreTrailingSlashWhenValidatingAudience = false,
            RequireExpirationTime = true,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
            NameClaimType = "sub",
            RoleClaimType = "role"
        };
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = ValidateAccountAsync,
            OnMessageReceived = context =>
            {
                var request = context.Request;
                if (request.IsHttps && request.Path == "/hubs/chat" &&
                    (context.HttpContext.WebSockets.IsWebSocketRequest ||
                     request.Headers.Accept.ToString().Contains("text/event-stream", StringComparison.OrdinalIgnoreCase)))
                    context.Token = request.Query["access_token"];
                return Task.CompletedTask;
            }
        };
    }

    private static async Task ValidateAccountAsync(TokenValidatedContext context)
    {
        var principal = context.Principal!;
        if (!Guid.TryParse(principal.FindFirstValue("sub"), out var id))
        {
            context.Fail("Mã người dùng không hợp lệ.");
            return;
        }
        var services = context.HttpContext.RequestServices;
        var verifier = services.GetRequiredService<IAccountVerifier>();
        var account = await verifier.FindActiveAsync(id, context.HttpContext.RequestAborted);
        if (account is null || account.SessionVersion != principal.FindFirstValue("ver") ||
            AccountRoles.For(account.DomainUser) != principal.FindFirstValue("role"))
        {
            context.Fail("Phiên đăng nhập không còn hợp lệ.");
            return;
        }
        services.GetRequiredService<RequestUser>().Authenticate(account);
    }
}

internal static class AuthenticationRegistration
{
    public static void AddSchoolLogin(this IServiceCollection services, IConfiguration configuration)
    {
        var domains = configuration.GetSection("Authentication:AllowedEmailDomains").Get<string[]>() ?? [];
        services.AddThesisIdentity(new CampusEmailPolicy(domains),
            configuration.GetValue<int>("Authentication:MaxFailedAttempts"),
            TimeSpan.FromMinutes(configuration.GetValue<int>("Authentication:LockoutMinutes")));
        var tokens = new JwtAccessTokens(configuration, TimeProvider.System);
        services.AddSingleton<IAccessTokenIssuer>(tokens);
        services.AddScoped<LoginService>();
        services.AddScoped<RequestUser>();
        services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<RequestUser>());
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(tokens.Configure);
        services.AddAuthorization(options =>
        {
            options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
            foreach (var role in new[] { AccountRoles.AdminRole, AccountRoles.LecturerRole, AccountRoles.StudentRole })
                options.AddPolicy(role, policy => policy.RequireAuthenticatedUser().RequireRole(role));
        });
    }
}
