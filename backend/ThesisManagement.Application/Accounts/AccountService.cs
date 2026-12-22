using System.Security.Cryptography;
using ThesisManagement.Application.Authentication;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;

namespace ThesisManagement.Application.Accounts;

// UC17: quản trị tạo, nhập từ tệp, sửa, khóa, mở khóa tài khoản và cấp lại mật khẩu.
public sealed class AccountService(IAccountStore store, ICurrentUser current, TimeProvider clock,
    CampusEmailPolicy emails)
{
    private Admin Admin() => RoundAccess.ActiveUser(current) as Admin ?? throw new UnauthorizedAccessException();

    public Task<IReadOnlyList<AccountDto>> ListAsync(CancellationToken token) =>
        store.ListAsync(Admin().Id, token);

    public Task<CreatedAccount> CreateAsync(string academicYear, AccountInput input, CancellationToken token)
    {
        var admin = Admin();
        var year = Text(academicYear, 32, "năm học");
        return AddAsync(admin, year, input, token);
    }

    // R1: mỗi dòng một giao dịch; dòng lỗi được báo, dòng hợp lệ vẫn được lưu.
    public async Task<AccountImportResult> ImportAsync(string academicYear, TextReader file, CancellationToken token)
    {
        var admin = Admin();
        var year = Text(academicYear, 32, "năm học");
        var parsed = AccountFileReader.Read(file, token);
        var created = new List<CreatedAccount>();
        var errors = parsed.Errors.ToList();
        foreach (var row in parsed.Rows)
        {
            try { created.Add(await AddAsync(admin, year, row.Input, token)); }
            catch (AccountException ex) { errors.Add(new(row.Line, ex.Message)); }
        }
        return new(created, errors.OrderBy(e => e.Line).ToArray());
    }

    public Task<AccountDto> EditAsync(Guid accountId, AccountEdit input, CancellationToken token) =>
        ChangeAsync(accountId, AccountAction.Edited, async (work, account) =>
        {
            var name = Text(input.FullName, 255, "họ tên");
            var email = Email(input.Email);
            if (await work.EmailTakenAsync(email, accountId, token)) throw new AccountException("Email đã được sử dụng.");
            var department = await DepartmentAsync(work, input.Department,
                AccountDto.DepartmentOf(account.User)?.Id, token);
            if (account.User is Lecturer lecturer) lecturer.MoveTo(department);
            else if (account.User is Student student) student.MoveTo(department);
            account.User.Rename(name);
            if (email != account.Email) await work.ChangeEmailAsync(accountId, email);
            return Describe(account.User, email);
        }, token);

    // R2: khóa thì phiên đang mở mất hiệu lực, dữ liệu đồ án giữ nguyên.
    public Task<AccountDto> LockAsync(Guid accountId, CancellationToken token) =>
        ChangeAsync(accountId, AccountAction.Locked, async (work, account) =>
        {
            account.User.Disable();
            await work.EndSessionsAsync(accountId);
            return Describe(account.User, account.Email);
        }, token);

    public Task<AccountDto> UnlockAsync(Guid accountId, CancellationToken token) =>
        ChangeAsync(accountId, AccountAction.Unlocked, (_, account) =>
        {
            account.User.Activate();
            return Task.FromResult(Describe(account.User, account.Email));
        }, token);

    public Task<NewPassword> ResetPasswordAsync(Guid accountId, CancellationToken token) =>
        ChangeAsync(accountId, AccountAction.PasswordReset, async (work, _) =>
        {
            var password = GeneratePassword();
            await work.ResetPasswordAsync(accountId, password);
            return new NewPassword(password);
        }, token);

    private Task<CreatedAccount> AddAsync(Admin admin, string year, AccountInput input, CancellationToken token) =>
        store.ChangeAsync(async work =>
        {
            var name = Text(input.FullName, 255, "họ tên");                            // bước 3
            var code = Text(input.Code, 64, "mã");
            var email = Email(input.Email);
            if (await work.CodeTakenAsync(code, token)) throw new AccountException("Mã đã được sử dụng.");
            if (await work.EmailTakenAsync(email, null, token)) throw new AccountException("Email đã được sử dụng.");
            var department = await DepartmentAsync(work, input.Department, null, token);
            User user = input.Kind switch
            {
                AccountKind.Student => admin.CreateStudent(code, name, code, department),
                AccountKind.Lecturer => admin.CreateLecturer(code, name, department),
                _ => throw new AccountException("Loại tài khoản không hợp lệ.")
            };
            var password = GeneratePassword();
            await work.CreateAsync(user, email, password, admin.Id, year, token);      // bước 4
            work.Record(new(user.Id, admin.Id, AccountAction.Created, clock.GetUtcNow())); // bước 5
            return new CreatedAccount(Describe(user, email), password);
        }, token);

    private Task<T> ChangeAsync<T>(Guid accountId, AccountAction action,
        Func<IAccountWorkspace, ManagedAccount, Task<T>> change, CancellationToken token)
    {
        var admin = Admin();
        return store.ChangeAsync(async work =>
        {
            var account = await work.FindAsync(accountId, admin.Id, token) ?? throw new KeyNotFoundException();
            var result = await change(work, account);
            work.Record(new(accountId, admin.Id, action, clock.GetUtcNow()));
            return result;
        }, token);
    }

    private static async Task<Department> DepartmentAsync(IAccountWorkspace work, string? value,
        Guid? currentId, CancellationToken token) =>
        await work.DepartmentAsync(Text(value, 255, "bộ môn"), currentId, token)
        ?? throw new AccountException("Không tìm thấy bộ môn hoặc bộ môn đã ngừng sử dụng.");

    private string Email(string? value)
    {
        var email = Text(value, 254, "email");
        return emails.Accepts(email) ? email : throw new AccountException("Email không thuộc tên miền của trường.");
    }

    private static string Text(string? value, int limit, string field)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new AccountException($"Thiếu {field}.");
        var text = value.Trim();
        return text.Length <= limit ? text : throw new AccountException($"Trường {field} vượt quá {limit} ký tự.");
    }

    // 14 ký tự ngẫu nhiên; phần đuôi để luôn đạt chính sách mật khẩu của Identity.
    private static string GeneratePassword() => RandomNumberGenerator.GetString(
        "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789", 14) + "aA1!";

    private static AccountDto Describe(User user, string email) => AccountDto.From(user, email);
}