using ThesisManagement.Application.Authentication;
using System.Text.Json.Serialization;
using ThesisManagement.Domain.Entities;

namespace ThesisManagement.Application.Accounts;

// Quản trị chỉ gán loại tài khoản; vai trò trên từng đồ án do UC02, UC10, UC13 gán.
[JsonConverter(typeof(JsonStringEnumConverter<AccountKind>))]
public enum AccountKind { Student, Lecturer }
public enum AccountAction { Created, Edited, Locked, Unlocked, PasswordReset }

public sealed record AccountInput(string FullName, string Code, string Email, AccountKind Kind, string? Department);
public sealed record AccountEdit(string FullName, string Email, Guid? DepartmentId);
public sealed record AccountDto(Guid Id, string Code, string FullName, string Email, string Role,
    Guid? DepartmentId, string? Department, string Status)
{
    public static AccountDto From(User user, string email) => new(user.Id, user.AccountName, user.FullName, email,
        AccountRoles.For(user), DepartmentOf(user)?.Id, DepartmentOf(user)?.Name, user.Status.ToString());

    public static Department? DepartmentOf(User user) => user switch
    {
        Lecturer lecturer => lecturer.Department,
        Student student => student.Department,
        _ => null
    };
}
public sealed record CreatedAccount(AccountDto Account, string InitialPassword);
public sealed record NewPassword(string Password);

public sealed record AccountRow(long Line, AccountInput Input);
public sealed record AccountError(long Line, string Message);
public sealed record AccountFile(IReadOnlyList<AccountRow> Rows, IReadOnlyList<AccountError> Errors);
public sealed record AccountImportResult(IReadOnlyList<CreatedAccount> Created, IReadOnlyList<AccountError> Errors);

// Nhật ký không chứa mật khẩu.
public sealed record AccountEvent(Guid AccountId, Guid AdminId, AccountAction Action, DateTimeOffset At);

// Lỗi nghiệp vụ có thông báo hiển thị được cho quản trị.
public sealed class AccountException(string message) : Exception(message);

// Giới hạn tệp nhập, đọc từ cấu hình AccountImport.
public sealed record AccountImportLimits(long MaxBytes = 1024 * 1024, int MaxRows = 1000)
{
    public void RequireSize(long bytes)
    {
        if (bytes > MaxBytes) throw new AccountException($"Tệp vượt quá {MaxBytes / 1024} KB.");
    }
}

public sealed record ManagedAccount(User User, string Email);

// Các thao tác trong một giao dịch. Tầng Application không biết đến Identity.
public interface IAccountWorkspace
{
    Task<ManagedAccount?> FindAsync(Guid accountId, Guid adminId, CancellationToken token);
    // Khóa và đọc bộ môn theo Id. Bộ môn ngừng sử dụng chỉ trả về nếu là currentId.
    Task<Department?> DepartmentAsync(Guid id, Guid? currentId, CancellationToken token);
    // Tạo mới và nhập tệp: tìm theo mã, sau đó theo tên; nhiều bộ môn trùng tên thì báo lỗi.
    Task<Department?> DepartmentAsync(string codeOrName, CancellationToken token);
    Task<bool> CodeTakenAsync(string code, CancellationToken token);
    Task<bool> EmailTakenAsync(string email, Guid? exceptId, CancellationToken token);
    Task CreateAsync(User user, string email, string password, Guid adminId, string academicYear,
        CancellationToken token);
    Task ChangeEmailAsync(Guid accountId, string email);
    Task ResetPasswordAsync(Guid accountId, string password);
    Task EndSessionsAsync(Guid accountId);
    void Record(AccountEvent entry);
}

public interface IAccountStore
{
    Task<IReadOnlyList<AccountDto>> ListAsync(Guid adminId, CancellationToken token);
    Task<T> ChangeAsync<T>(Func<IAccountWorkspace, Task<T>> change, CancellationToken token);
}