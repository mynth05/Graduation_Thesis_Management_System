using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThesisManagement.Application.Authentication;
using ThesisManagement.Application.Rounds;

namespace ThesisManagement.API.Controllers;

public sealed record CapacityInput([Required, Range(0, int.MaxValue)] int? Capacity);
public sealed record CreditsInput([Required, Range(0, int.MaxValue)] int? RemainingCredits);

[ApiController]
[Route("api/rounds")]
[Authorize]
public sealed class RoundsController(ThesisRoundService rounds, CreditService credits,
    IEligibilityChecker eligibility, ICurrentUser current, IRoundDirectory directory) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<RoundSummary>> Directory(CancellationToken token) => directory.ListAsync(token);

    [HttpPost]
    [Authorize(Policy = AccountRoles.AdminRole)]
    public async Task<ActionResult<RoundDto>> Create(CreateRoundRequest request, CancellationToken token)
    {
        if (request.Milestones.Any(m => m is null || m.At.UtcDateTime.Year < 1000) ||
            request.Name.Length > 255 || request.AcademicYear.Length > 32)
            return BadRequest();
        var result = await rounds.CreateAsync(request, token);
        return CreatedAtAction(nameof(Get), new { roundId = result.Id }, result);
    }

    [HttpGet("{roundId:guid}")]
    public Task<RoundDto> Get(Guid roundId, CancellationToken token) => rounds.GetAsync(roundId, token);

    [HttpPost("{roundId:guid}/open")]
    [Authorize(Policy = AccountRoles.AdminRole)]
    public Task<RoundDto> Open(Guid roundId, CancellationToken token) => rounds.OpenAsync(roundId, token);

    [HttpPut("{roundId:guid}/milestones")]
    [Authorize(Policy = AccountRoles.AdminRole)]
    public Task<RoundDto> Reschedule(Guid roundId, MilestoneDto input, CancellationToken token) =>
        rounds.RescheduleAsync(roundId, input, token);

    [HttpPut("{roundId:guid}/quotas/{lecturerId:guid}")]
    [Authorize(Policy = AccountRoles.AdminRole)]
    public Task<RoundDto> SetQuota(Guid roundId, Guid lecturerId, CapacityInput input, CancellationToken token) =>
        rounds.SetQuotaAsync(roundId, lecturerId, input.Capacity!.Value, token);

    [HttpPut("{roundId:guid}/credits/{studentId:guid}")]
    [Authorize(Policy = AccountRoles.AdminRole)]
    public Task<EligibilityDto> Update(Guid roundId, Guid studentId, CreditsInput input, CancellationToken token) =>
        credits.UpdateAsync(roundId, studentId, input.RemainingCredits!.Value, token);

    [HttpPost("{roundId:guid}/credits")]
    [Authorize(Policy = AccountRoles.AdminRole)]
    [ProducesResponseType<CreditImportResult>(400)]
    public async Task<ActionResult<CreditImportResult>> Import(Guid roundId, IFormFile file, CancellationToken token)
    {
        using var reader = new StreamReader(file.OpenReadStream());
        var result = await credits.ImportAsync(roundId, reader, token);
        return result.Errors.Count == 0 ? Ok(result) : BadRequest(result);
    }

    [HttpGet("{roundId:guid}/eligibility")]
    [Authorize(Policy = AccountRoles.AdminRole)]
    public Task<IReadOnlyList<EligibilityDto>> List(Guid roundId, CancellationToken token) =>
        eligibility.ListAsync(roundId, token);

    [HttpGet("{roundId:guid}/eligibility/me")]
    [Authorize(Policy = AccountRoles.StudentRole)]
    public Task<EligibilityDto> Mine(Guid roundId, CancellationToken token) =>
        eligibility.CheckAsync(roundId, current.User.Id, token);
}
