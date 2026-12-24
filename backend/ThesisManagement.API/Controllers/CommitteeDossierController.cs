using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThesisManagement.Application.Authentication;
using ThesisManagement.Application.Committees;

namespace ThesisManagement.API.Controllers;

// UC22: thành viên hội đồng xem hồ sơ và đánh giá phản biện, chỉ đọc.
[ApiController]
[Authorize(Policy = AccountRoles.LecturerRole)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/defenses")]
public sealed class CommitteeDossierController(CommitteeDossierService service) : ControllerBase
{
    [HttpGet]
    public Task<CommitteeThesisItem[]> Assigned(CancellationToken token) => service.AssignedAsync(token);

    [HttpGet("{thesisId:guid}")]
    public Task<CommitteeDossierDto> Dossier(Guid thesisId, CancellationToken token) =>
        service.DossierAsync(thesisId, token);

    [HttpGet("{thesisId:guid}/final-report")]
    public async Task<IActionResult> FinalReport(Guid thesisId, CancellationToken token)
    {
        var data = await service.DownloadFinalAsync(thesisId, token);
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(data.Bytes, data.File.ContentType, data.File.FileName);
    }
}
