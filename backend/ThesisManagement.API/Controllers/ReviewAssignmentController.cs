using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThesisManagement.Application.Authentication;
using ThesisManagement.Application.PeerReview;

namespace ThesisManagement.API.Controllers;

public sealed record AssignReviewerInput([Required] Guid ReviewerId);

// UC10: quản trị phân công giảng viên phản biện.
[ApiController]
[Authorize(Policy = AccountRoles.AdminRole)]
[Route("api")]
public sealed class ReviewAssignmentController(ReviewAssignmentService service) : ControllerBase
{
    [HttpGet("rounds/{roundId:guid}/reviews/waiting")]
    public Task<ReviewCandidateDto[]> Waiting(Guid roundId, CancellationToken token) =>
        service.WaitingAsync(roundId, token);

    [HttpGet("rounds/{roundId:guid}/reviewers")]
    public Task<ReviewerOptionDto[]> Reviewers(Guid roundId, CancellationToken token) =>
        service.ReviewersAsync(roundId, token);

    [HttpPost("theses/{thesisId:guid}/reviewer")]
    public Task<ReviewAssignmentDto> Assign(Guid thesisId, AssignReviewerInput input, CancellationToken token) =>
        service.AssignAsync(thesisId, input.ReviewerId, token);
}