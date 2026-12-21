using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThesisManagement.Application.Authentication;
using ThesisManagement.Application.PeerReview;

namespace ThesisManagement.API.Controllers;

// UC11: giảng viên phản biện xem hồ sơ được chuyển, chỉ đọc.
// UC12: giảng viên phản biện lưu nháp và công bố đánh giá.
[ApiController]
[Authorize(Policy = AccountRoles.LecturerRole)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/reviews")]
public sealed class ReviewController(ReviewDossierService service, ReviewEvaluationService evaluations)
    : ControllerBase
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

    [HttpGet("{thesisId:guid}/evaluation")]
    public Task<EvaluationDto> Evaluation(Guid thesisId, CancellationToken token) =>
        evaluations.GetAsync(thesisId, token);

    // M2: lưu nháp.
    [HttpPut("{thesisId:guid}/evaluation")]
    public Task<EvaluationDto> SaveDraft(Guid thesisId, EvaluationInput input, CancellationToken token) =>
        evaluations.SaveDraftAsync(thesisId, input, token);

    // Bước 4: công bố và khóa.
    [HttpPost("{thesisId:guid}/evaluation/publish")]
    public Task<EvaluationDto> Publish(Guid thesisId, EvaluationInput input, CancellationToken token) =>
        evaluations.PublishAsync(thesisId, input, token);
}