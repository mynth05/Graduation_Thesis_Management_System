using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThesisManagement.Application.Authentication;
using ThesisManagement.Application.Supervision;

namespace ThesisManagement.API.Controllers;

public sealed record RegistrationInput(Guid LecturerId, string? Message);
public sealed record RejectionInput([Required] string Reason);

[ApiController]
[Authorize]
[Route("api/rounds/{roundId:guid}/supervision")]
public sealed class SupervisionController(SupervisionService service) : ControllerBase
{
    [HttpGet("lecturers")]
    [Authorize(Policy = AccountRoles.StudentRole)]
    public Task<LecturerDto[]> Available(Guid roundId, CancellationToken token) =>
        service.AvailableAsync(roundId, token);

    [HttpGet("mine")]
    [Authorize(Policy = AccountRoles.StudentRole)]
    public Task<RequestDto[]> Mine(Guid roundId, CancellationToken token) =>
        service.HistoryAsync(roundId, token);

    [HttpPost("requests")]
    [Authorize(Policy = AccountRoles.StudentRole)]
    public Task<RequestDto> Register(Guid roundId, RegistrationInput input, CancellationToken token) =>
        service.RegisterAsync(roundId, input.LecturerId, input.Message, token);

    [HttpGet("pending")]
    [Authorize(Policy = AccountRoles.LecturerRole)]
    public Task<RequestDto[]> Pending(Guid roundId, CancellationToken token) =>
        service.PendingAsync(roundId, token);

    [HttpPost("requests/{requestId:guid}/approve")]
    [Authorize(Policy = AccountRoles.LecturerRole)]
    public Task<RequestDto> Approve(Guid roundId, Guid requestId, CancellationToken token) =>
        service.ApproveAsync(roundId, requestId, token);

    [HttpPost("requests/{requestId:guid}/reject")]
    [Authorize(Policy = AccountRoles.LecturerRole)]
    public Task<RequestDto> Reject(Guid roundId, Guid requestId, RejectionInput input, CancellationToken token) =>
        service.RejectAsync(roundId, requestId, input.Reason, token);

    [HttpGet("~/api/supervision/notifications")]
    public Task<IReadOnlyList<AlertDto>> Alerts(CancellationToken token) => service.AlertsAsync(token);
}
