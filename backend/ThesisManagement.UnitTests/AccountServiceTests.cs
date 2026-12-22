using ThesisManagement.Application.Accounts;
using ThesisManagement.Application.Authentication;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;

namespace ThesisManagement.UnitTests;

public sealed class AccountServiceTests
{
    private readonly Admin _admin = new("admin", "Admin");
    private readonly FakeStore _store = new();

    private AccountService Service(User? user = null) => new(_store, new Current(user ?? _admin),
        TimeProvider.System, new CampusEmailPolicy(["campus.test"]), new AccountImportLimits(MaxRows: 5));

    private static AccountInput Student(string code = "001", string email = "s@campus.test") =>
        new("Sinh viên", code, email, AccountKind.Student, "CNTT");

    [Fact]
    public async Task CreateReturnsActiveAccountWithPasswordAndJournal()
    {
        var created = await Service().CreateAsync("2026-2027", Student(), default);
        Assert.Equal("Active", created.Account.Status);
        Assert.Equal("Student", created.Account.Role);
        Assert.NotEmpty(created.InitialPassword);
        Assert.Equal(AccountAction.Created, Assert.Single(_store.Journal).Action);
    }

    [Theory]
    [InlineData("", "s@campus.test")]
    [InlineData("001", "")]
    [InlineData("001", "s@gmail.com")]
    public async Task InvalidInputIsRejected(string code, string email)
    {
        await Assert.ThrowsAsync<AccountException>(() =>
            Service().CreateAsync("2026-2027", Student(code, email), default));
        Assert.Empty(_store.Accounts);
    }

    [Fact]
    public async Task DuplicateEmailIsRejected()
    {
        await Service().CreateAsync("2026-2027", Student(), default);
        await Assert.ThrowsAsync<AccountException>(() =>
            Service().CreateAsync("2026-2027", Student("002", "S@campus.test"), default));
    }

    [Fact]
    public async Task ImportKeepsValidRowsAndReportsBadLines()
    {
        const string csv = """
            FullName,Code,Email,Type,Department
            An,001,an@campus.test,Student,CNTT
            Bình,002,an@campus.test,Student,CNTT
            Chi,GV1,chi@campus.test,Lecturer,CNTT
            Dung,GV2,dung@campus.test,Lecturer,Không có
            Em,003,em@campus.test,Admin,
            """;
        var result = await Service().ImportAsync("2026-2027", new StringReader(csv), default);
        Assert.Equal(["001", "GV1"], result.Created.Select(c => c.Account.Code));
        Assert.Equal([3L, 5L, 6L], result.Errors.Select(e => e.Line));
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(6, false)]
    public async Task ImportRejectsWholeFileOverRowLimit(int count, bool accepted)
    {
        var csv = "FullName,Code,Email,Type,Department\n" + string.Join("\n", Enumerable.Range(1, count)
            .Select(i => $"SV {i},{i},s{i}@campus.test,Student,CNTT"));
        var import = () => Service().ImportAsync("2026-2027", new StringReader(csv), default);
        if (accepted) Assert.Equal(count, (await import()).Created.Count);
        else await Assert.ThrowsAsync<AccountException>(import);
        Assert.Equal(accepted ? count : 0, _store.Accounts.Count);
    }

    [Fact]
    public void ImportSizeIsLimited()
    {
        var limits = new AccountImportLimits(MaxBytes: 1024);
        limits.RequireSize(1024);
        Assert.Throws<AccountException>(() => limits.RequireSize(1025));
    }

    [Fact]
    public async Task LockEndsSessionsAndUnlockRestores()
    {
        var id = (await Service().CreateAsync("2026-2027", Student(), default)).Account.Id;
        Assert.Equal("Disabled", (await Service().LockAsync(id, default)).Status);
        Assert.Equal(id, Assert.Single(_store.EndedSessions));
        Assert.Equal("Active", (await Service().UnlockAsync(id, default)).Status);
    }

    [Fact]
    public async Task EditChangesNameAndEmail()
    {
        var account = (await Service().CreateAsync("2026-2027", Student(), default)).Account;
        var edited = await Service().EditAsync(account.Id,
            new("Tên mới", "moi@campus.test", account.DepartmentId), default);
        Assert.Equal(("Tên mới", "moi@campus.test"), (edited.FullName, edited.Email));
    }

    [Fact]
    public async Task ResetPasswordIssuesNewPassword()
    {
        var created = await Service().CreateAsync("2026-2027", Student(), default);
        var reset = await Service().ResetPasswordAsync(created.Account.Id, default);
        Assert.NotEqual(created.InitialPassword, reset.Password);
        Assert.Equal(AccountAction.PasswordReset, _store.Journal[^1].Action);
    }

    [Fact]
    public async Task OnlyActiveAdminCanManage()
    {
        var student = _admin.CreateStudent("s", "S", "s");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            Service(student).CreateAsync("2026-2027", Student(), default));
    }

    [Fact]
    public async Task UnknownAccountIsNotFound() =>
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Service().LockAsync(Guid.NewGuid(), default));

    private sealed record Current(User User) : ICurrentUser;

    private sealed class FakeStore : IAccountStore, IAccountWorkspace
    {
        private readonly Department _department = new("CNTT");
        public Dictionary<Guid, ManagedAccount> Accounts { get; } = [];
        public List<AccountEvent> Journal { get; } = [];
        public List<Guid> EndedSessions { get; } = [];

        public Task<IReadOnlyList<AccountDto>> ListAsync(Guid adminId, CancellationToken token) =>
            throw new NotSupportedException();
        public Task<T> ChangeAsync<T>(Func<IAccountWorkspace, Task<T>> change, CancellationToken token) => change(this);
        public Task<ManagedAccount?> FindAsync(Guid id, Guid adminId, CancellationToken token) =>
            Task.FromResult(Accounts.GetValueOrDefault(id));
        public Task<Department?> DepartmentAsync(Guid id, Guid? currentId, CancellationToken token) =>
            Task.FromResult(id == _department.Id ? _department : null);
        public Task<Department?> DepartmentAsync(string name, CancellationToken token) =>
            Task.FromResult(name == _department.Name ? _department : null);
        public Task<bool> CodeTakenAsync(string code, CancellationToken token) =>
            Task.FromResult(Accounts.Values.Any(a => a.User.AccountName == code));
        public Task<bool> EmailTakenAsync(string email, Guid? exceptId, CancellationToken token) =>
            Task.FromResult(Accounts.Values.Any(a => a.User.Id != exceptId &&
                a.Email.Equals(email, StringComparison.OrdinalIgnoreCase)));
        public Task CreateAsync(User user, string email, string password, Guid adminId, string year,
            CancellationToken token)
        {
            Accounts.Add(user.Id, new(user, email));
            return Task.CompletedTask;
        }
        public Task ChangeEmailAsync(Guid id, string email)
        {
            Accounts[id] = Accounts[id] with { Email = email };
            return Task.CompletedTask;
        }
        public Task ResetPasswordAsync(Guid id, string password) => Task.CompletedTask;
        public Task EndSessionsAsync(Guid id)
        {
            EndedSessions.Add(id);
            return Task.CompletedTask;
        }
        public void Record(AccountEvent entry) => Journal.Add(entry);
    }
}