using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThesisManagement.Application.Authentication;
using ThesisManagement.Application.PeerReview;

namespace ThesisManagement.API.Controllers;

// UC11: giảng viên phản biện xem hồ sơ được chuyển, chỉ đọc.
[ApiController]
[Authorize(Policy = AccountRoles.LecturerRole)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/reviews")]
public sealed class ReviewController(ReviewDossierService service) : ControllerBase
{
    [HttpGet]
    public Task<ReviewThesisItem[]> Assigned(CancellationToken token) => service.AssignedAsync(token);

    [HttpGet("{thesisId:guid}")]
    public Task<ReviewDossierDto> Dossier(Guid thesisId, CancellationToken token) =>
        service.DossierAsync(thesisId, token);

    [HttpGet("{thesisId:guid}/final-report")]
    public async Task<IActionResult> FinalReport(Guid thesisId, CancellationToken token)
    {
        var data = await service.DownloadFinalAsync(thesisId, token);
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(data.Bytes, data.File.ContentType, data.File.FileName);
    }
}