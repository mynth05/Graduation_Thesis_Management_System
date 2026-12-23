using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThesisManagement.Application.Authentication;
using ThesisManagement.Application.Grading;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.API.Controllers;

// UC14: giảng viên nhập điểm theo vai trò (hướng dẫn, phản biện, hội đồng).
[ApiController]
[Authorize(Policy = AccountRoles.LecturerRole)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/grading")]
public sealed class GradingController(GradingService service) : ControllerBase
{
    // Bước 1: đồ án và loại điểm giảng viên được nhập.
    [HttpGet]
    public Task<GradingThesisDto[]> List(CancellationToken token) => service.ListAsync(token);

    // Bước 2–5, O2: nhập hoặc sửa điểm. type: Supervisor, Reviewer hoặc Defense.
    [HttpPut("{thesisId:guid}/{type}")]
    public Task<ScoreDto> Save(Guid thesisId, ScoreType type, ScoreInput input, CancellationToken token) =>
        service.SaveAsync(thesisId, type, input, token);
}