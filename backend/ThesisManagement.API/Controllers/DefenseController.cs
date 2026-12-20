using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThesisManagement.Application.Authentication;
using ThesisManagement.Application.Defense;

namespace ThesisManagement.API.Controllers;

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
    public Task<DefenseCandidateDto> Approve(Guid thesisId, CancellationToken token) =>
        service.ApproveAsync(thesisId, token);

    [HttpPost("theses/{thesisId:guid}/defense/reject")]
    public Task<DefenseCandidateDto> Reject(Guid thesisId, RejectionInput input, CancellationToken token) =>
        service.RejectAsync(thesisId, input.Reason, token);
}