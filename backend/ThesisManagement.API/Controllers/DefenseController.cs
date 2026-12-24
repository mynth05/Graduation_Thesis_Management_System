using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThesisManagement.Application.Authentication;
using ThesisManagement.Application.Defense;

namespace ThesisManagement.API.Controllers;

// ReportVersion: phiên bản báo cáo cuối giảng viên đã xem. Nếu sinh viên đã nộp bản mới thì trả 409.
public sealed record DefenseApprovalInput([Range(1, int.MaxValue)] int ReportVersion);
public sealed record DefenseRejectionInput([Required] string Reason, [Range(1, int.MaxValue)] int ReportVersion);

// UC09: giảng viên hướng dẫn xác nhận điều kiện bảo vệ.
[ApiController]
[Authorize(Policy = AccountRoles.LecturerRole)]
[Route("api")]
public sealed class DefenseController(DefenseEligibilityService service) : ControllerBase
{
    [HttpGet("rounds/{roundId:guid}/defense/waiting")]
    public Task<DefenseCandidateDto[]> Waiting(Guid roundId, CancellationToken token) =>
        service.WaitingAsync(roundId, token);

    [HttpPost("theses/{thesisId:guid}/defense/approve")]
    public Task<DefenseCandidateDto> Approve(Guid thesisId, DefenseApprovalInput input, CancellationToken token) =>
        service.ApproveAsync(thesisId, input.ReportVersion, token);

    [HttpPost("theses/{thesisId:guid}/defense/reject")]
    public Task<DefenseCandidateDto> Reject(Guid thesisId, DefenseRejectionInput input, CancellationToken token) =>
        service.RejectAsync(thesisId, input.Reason, input.ReportVersion, token);
}