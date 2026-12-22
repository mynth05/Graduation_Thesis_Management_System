using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThesisManagement.Application.Authentication;
using ThesisManagement.Application.Statistics;

namespace ThesisManagement.API.Controllers;

// Lý do kết thúc đồ án dừng trước khi bảo vệ.
public sealed record CloseThesisInput([Required, MaxLength(1000)] string Reason);

// UC20: thống kê theo đợt và lưu trữ khi kết thúc đợt.
[ApiController]
[Authorize(Policy = AccountRoles.AdminRole)]
[Route("api/rounds/{roundId:guid}")]
public sealed class StatisticsController(StatisticsService service) : ControllerBase
{
    [HttpGet("statistics")]
    public Task<RoundStatisticsDto> Get(Guid roundId, CancellationToken token) => service.GetAsync(roundId, token);

    [HttpGet("statistics/export")]
    public async Task<FileContentResult> Export(Guid roundId, CancellationToken token) =>
        File(await service.ExportAsync(roundId, token), "text/csv", "thong-ke.csv");

    [HttpPost("archive")]
    public Task<RoundStatisticsDto> Archive(Guid roundId, CancellationToken token) =>
        service.ArchiveAsync(roundId, token);

    [HttpPost("theses/{thesisId:guid}/close")]
    public Task<RoundStatisticsDto> CloseThesis(Guid roundId, Guid thesisId, CloseThesisInput input,
        CancellationToken token) => service.CloseThesisAsync(roundId, thesisId, input.Reason, token);
}