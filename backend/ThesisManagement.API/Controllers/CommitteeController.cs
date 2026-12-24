using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThesisManagement.Application.Authentication;
using ThesisManagement.Application.Committees;

namespace ThesisManagement.API.Controllers;

// UC13: quản trị lập hội đồng bảo vệ và sửa thành viên trước buổi bảo vệ.
[ApiController]
[Authorize(Policy = AccountRoles.AdminRole)]
[Route("api/rounds/{roundId:guid}/committees")]
public sealed class CommitteeController(CommitteeService service) : ControllerBase
{
    // N5: các hội đồng đã lập mà quản trị được sửa.
    [HttpGet]
    public Task<ScheduledCommitteeDto[]> List(Guid roundId, CancellationToken token) =>
        service.ListAsync(roundId, token);
        
    // N4: đồ án đã có đánh giá phản biện công bố, chưa xếp hội đồng.
    [HttpGet("ready")]
    public Task<ReadyThesisDto[]> Ready(Guid roundId, CancellationToken token) =>
        service.ReadyAsync(roundId, token);

    [HttpPost]
    public Task<CommitteeDto> Create(Guid roundId, CommitteeInput input, CancellationToken token) =>
        service.CreateAsync(roundId, input, token);

    // N5: sửa thành viên trước buổi bảo vệ.
    [HttpPut("{committeeId:guid}/members")]
    public Task<CommitteeDto> ChangeMembers(Guid roundId, Guid committeeId, MembersInput input,
        CancellationToken token) =>
        service.ChangeMembersAsync(roundId, committeeId, input, token);
}