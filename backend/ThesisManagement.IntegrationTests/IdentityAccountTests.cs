using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ThesisManagement.Application.Authentication;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Infrastructure.Authentication;
using ThesisManagement.Infrastructure.Persistence;

namespace ThesisManagement.IntegrationTests;

public sealed class IdentityAccountTests
{
    [MySqlFact]
    public async Task OneAccountPerDomainUserAndUniqueSchoolEmail()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddThesisPersistence(database.ConnectionString);
        services.AddThesisIdentity(new CampusEmailPolicy(["campus.test"]), 3, TimeSpan.FromMinutes(5));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ThesisDbContext>();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityAccount>>();
        var admin = new Admin("admin", "Admin");
        var student = admin.CreateStudent("s", "S", "001");
        db.AddRange(admin, student);
        await db.SaveChangesAsync();
        var input = Guid.NewGuid().ToString("N") + "aA!1";
        var user = new IdentityAccount(student, "s@campus.test");
        Assert.True((await manager.CreateAsync(user, input)).Succeeded);
        Assert.False((await manager.CreateAsync(new IdentityAccount(admin, "S@campus.test"), input)).Succeeded);
        Assert.False((await manager.CreateAsync(new IdentityAccount(admin, "a@other.test"), input)).Succeeded);
        db.ChangeTracker.Clear();
        var saved = await manager.FindByEmailAsync("S@CAMPUS.TEST");
        Assert.NotNull(saved);
        Assert.Equal(student.Id, saved.Id);
        Assert.NotEqual(input, saved.PasswordHash);
        Assert.True(await manager.CheckPasswordAsync(saved, input));
        Assert.Single(await db.Users.ToListAsync());
        Assert.IsType<Student>(await db.DomainUsers.FindAsync(saved.Id));
        var verifier = scope.ServiceProvider.GetRequiredService<IAccountVerifier>();
        var verified = await verifier.VerifyAsync("S@campus.test", input, default);
        Assert.Equal(student.Id, verified?.DomainUser.Id);
        Assert.Null(await verifier.VerifyAsync("s@campus.test", Guid.NewGuid().ToString(), default));
        Assert.Equal(1, saved.AccessFailedCount);
        Assert.NotNull(await verifier.VerifyAsync("s@campus.test", input, default));
        Assert.Equal(0, saved.AccessFailedCount);
        for (var i = 0; i < 3; i++)
            Assert.Null(await verifier.VerifyAsync("s@campus.test", Guid.NewGuid().ToString(), default));
        Assert.True(await manager.IsLockedOutAsync(saved));
        Assert.Null(await verifier.VerifyAsync("s@campus.test", input, default));
        Assert.Null(await verifier.FindActiveAsync(student.Id, default));
    }
}
