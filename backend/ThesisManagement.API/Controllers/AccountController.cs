using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThesisManagement.Application.Accounts;
using ThesisManagement.Application.Authentication;

namespace ThesisManagement.API.Controllers;

// UC17: không có API xóa; tài khoản chỉ được khóa (R3).
[ApiController]
[Authorize(Policy = AccountRoles.AdminRole)]
[Route("api/accounts")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)] // phản hồi có thể chứa mật khẩu ban đầu
public sealed class AccountController(AccountService service, AccountImportLimits limits) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<AccountDto>> List(CancellationToken token) => service.ListAsync(token);

    [HttpPost]
    public Task<CreatedAccount> Create([FromQuery] string academicYear, AccountInput input,
        CancellationToken token) => service.CreateAsync(academicYear, input, token);

    [HttpPost("import")]
    public async Task<AccountImportResult> Import([FromQuery] string academicYear, IFormFile file,
        CancellationToken token)
    {
        limits.RequireSize(file.Length);
        using var reader = new StreamReader(file.OpenReadStream());
        return await service.ImportAsync(academicYear, reader, token);
    }

    [HttpPut("{accountId:guid}")]
    public Task<AccountDto> Edit(Guid accountId, AccountEdit input, CancellationToken token) =>
        service.EditAsync(accountId, input, token);

    [HttpPost("{accountId:guid}/lock")]
    public Task<AccountDto> Lock(Guid accountId, CancellationToken token) => service.LockAsync(accountId, token);

    [HttpPost("{accountId:guid}/unlock")]
    public Task<AccountDto> Unlock(Guid accountId, CancellationToken token) => service.UnlockAsync(accountId, token);

    [HttpPost("{accountId:guid}/password")]
    public Task<NewPassword> ResetPassword(Guid accountId, CancellationToken token) =>
        service.ResetPasswordAsync(accountId, token);
}