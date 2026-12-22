using Microsoft.Extensions.DependencyInjection;
using ThesisManagement.Application.Accounts;
using ThesisManagement.Application.Authentication;
using ThesisManagement.Application.Catalog;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Infrastructure.Authentication;
using ThesisManagement.Infrastructure.Persistence;

namespace ThesisManagement.IntegrationTests;

// UC17, UC18: gán đúng bộ môn khi trùng tên và khi có người ngừng sử dụng danh mục cùng lúc.
public sealed class DepartmentAssignmentTests
{
    private sealed record Actor(User User) : ICurrentUser;

    private readonly Admin _admin = new("admin", "Admin");

    private ServiceProvider Services(MySqlDatabase database)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddThesisPersistence(database.ConnectionString);
        services.AddThesisIdentity(new CampusEmailPolicy(["campus.test"]), 3, TimeSpan.FromMinutes(5));
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(new AccountImportLimits());
        services.AddSingleton<ICurrentUser>(new Actor(_admin));
        services.AddScoped<IAccountStore, AccountStore>();
        services.AddScoped<AccountService>();
        services.AddScoped<ICatalogStore, CatalogStore>();
        services.AddScoped<CatalogService>();
        return services.BuildServiceProvider();
    }

    private static async Task<T> RunAsync<TService, T>(ServiceProvider services, Func<TService, Task<T>> action)
        where TService : notnull
    {
        await using var scope = services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    [MySqlFact]
    public async Task EditingEmailKeepsDepartmentEvenWhenNamesRepeatOrRetired()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var departments = new[] { "K1", "K2" }.Select(code =>
            new Department("BM-" + code, "Hệ thống", new Faculty(code, "Khoa " + code))).ToArray();
        await using (var db = database.CreateContext())
        {
            db.Add(_admin);
            db.AddRange(departments);
            await db.SaveChangesAsync();
        }
        await using var services = Services(database);

        for (var i = 0; i < departments.Length; i++)
        {
            var department = departments[i];
            var code = $"gv{i}";
            var created = await RunAsync<AccountService, CreatedAccount>(services, s => s.CreateAsync("2026",
                new("GV", code, code + "@campus.test", AccountKind.Lecturer, department.Code), default));
            Assert.Equal(department.Id, created.Account.DepartmentId);
            await RunAsync<CatalogService, CatalogDto>(services,
                s => s.RetireAsync(CatalogKind.Department, department.Id, default));
            await RunAsync<AccountService, AccountDto>(services, s => s.EditAsync(created.Account.Id,
                new("GV", code + "moi@campus.test", created.Account.DepartmentId), default));
            var saved = (await RunAsync<AccountService, IReadOnlyList<AccountDto>>(services, s => s.ListAsync(default)))
                .Single(a => a.Id == created.Account.Id);
            Assert.Equal((department.Id, code + "moi@campus.test"), (saved.DepartmentId, saved.Email));
            await RunAsync<CatalogService, CatalogDto>(services,
                s => s.RestoreAsync(CatalogKind.Department, department.Id, default));
        }

        // Tệp nhập ghi tên trùng thì báo lỗi đúng dòng, không tự chọn.
        const string csv = "FullName,Code,Email,Type,Department\n" +
            "A,001,a@campus.test,Student,Hệ thống\nB,002,b@campus.test,Student,BM-K2";
        var import = await RunAsync<AccountService, AccountImportResult>(services,
            s => s.ImportAsync("2026", new StringReader(csv), default));
        Assert.Equal(2, Assert.Single(import.Errors).Line);
        Assert.Equal(departments[1].Id, Assert.Single(import.Created).Account.DepartmentId);
    }

    [MySqlFact]
    public async Task ConcurrentRetirementIsSeenBeforeAssignment()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var faculty = new Faculty("K1", "Khoa");
        await using (var db = database.CreateContext())
        {
            db.AddRange(_admin, faculty);
            await db.SaveChangesAsync();
        }
        await using var services = Services(database);

        // Giao dịch 1 đã ngừng sử dụng khoa nhưng chưa commit; giao dịch 2 thêm bộ môn phải chờ rồi bị từ chối.
        await using var first = database.CreateContext();
        var retired = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var retirement = new CatalogStore(first).ChangeAsync(async work =>
        {
            (await work.FindAsync(CatalogKind.Faculty, faculty.Id, default))!.Retire();
            await first.SaveChangesAsync();
            retired.SetResult();
            await release.Task;
            return true;
        }, default);
        await retired.Task;
        var adding = RunAsync<CatalogService, CatalogDto>(services,
            s => s.AddAsync(CatalogKind.Department, new("BM1", "Bộ môn", faculty.Id), default));
        await Task.WhenAny(adding, Task.Delay(1000));
        Assert.False(adding.IsCompleted);
        release.SetResult();
        await retirement;
        await Assert.ThrowsAsync<CatalogException>(() => adding);
        Assert.Empty(await RunAsync<CatalogService, IReadOnlyList<CatalogDto>>(services,
            s => s.ListAsync(CatalogKind.Department, default)));
    }
}
