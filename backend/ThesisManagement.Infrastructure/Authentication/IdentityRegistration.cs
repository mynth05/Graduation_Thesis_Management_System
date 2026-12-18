using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using ThesisManagement.Application.Authentication;
using ThesisManagement.Infrastructure.Persistence;

namespace ThesisManagement.Infrastructure.Authentication;

public static class IdentityRegistration
{
    public static IServiceCollection AddThesisIdentity(this IServiceCollection services,
        CampusEmailPolicy emailPolicy, int failedAttempts, TimeSpan lockoutDuration)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(failedAttempts);
        if (lockoutDuration <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(lockoutDuration));
        services.AddSingleton(emailPolicy);
        services.AddScoped<IAccountVerifier, IdentityAccountVerifier>();
        services.AddIdentityCore<IdentityAccount>(options =>
        {
            options.User.RequireUniqueEmail = true;
            options.Lockout.AllowedForNewUsers = true;
            options.Lockout.MaxFailedAccessAttempts = failedAttempts;
            options.Lockout.DefaultLockoutTimeSpan = lockoutDuration;
        }).AddEntityFrameworkStores<ThesisDbContext>()
          .AddUserValidator<CampusAccountValidator>();
        return services;
    }
}

internal sealed class CampusAccountValidator(CampusEmailPolicy policy) : IUserValidator<IdentityAccount>
{
    public Task<IdentityResult> ValidateAsync(UserManager<IdentityAccount> manager, IdentityAccount user)
    {
        if (user.Id != Guid.Empty && policy.Accepts(user.Email) && user.UserName == user.Email)
            return Task.FromResult(IdentityResult.Success);
        return Task.FromResult(IdentityResult.Failed(new IdentityError
        {
            Code = "InvalidCampusAccount",
            Description = "Tài khoản cần mã người dùng và email trường hợp lệ."
        }));
    }
}
