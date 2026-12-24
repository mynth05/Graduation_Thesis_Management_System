using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThesisManagement.Application.Authentication;
using ThesisManagement.Application.Results;

namespace ThesisManagement.API.Controllers;

// UC15: quản trị tổng hợp, công bố và hiệu chỉnh kết quả.
[ApiController]
[Authorize(Policy = AccountRoles.AdminRole)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/rounds/{roundId:guid}/results")]
public sealed class ResultController(ResultService service) : ControllerBase
{
    // Bước 1–4, P1: bảng điểm theo đợt, lọc theo hội đồng nếu có.
    [HttpGet]
    public Task<ResultRowDto[]> Board(Guid roundId, [FromQuery] Guid? committeeId, CancellationToken token) =>
        service.BoardAsync(roundId, committeeId, token);

    // Bước 4–6: công bố các đồ án đủ điểm.
    [HttpPost("publish")]
    public Task<ResultRowDto[]> Publish(Guid roundId, PublishInput input, CancellationToken token) =>
        service.PublishAsync(roundId, input.CommitteeId, token);

    // P1: mở lại hạn nhập điểm khi còn thiếu điểm và đợt chưa lưu trữ.
    [HttpPost("reopen")]
    public Task<ResultRowDto[]> Reopen(Guid roundId, ReopenInput input, CancellationToken token) =>
        service.ReopenAsync(roundId, input, token);

    // P2: hiệu chỉnh sau công bố.
    [HttpPost("{thesisId:guid}/corrections")]
    public Task<ResultRowDto> Correct(Guid roundId, Guid thesisId, CorrectionInput input, CancellationToken token) =>
        service.CorrectAsync(roundId, thesisId, input, token);
}

// Hậu điều kiện (2): sinh viên xem kết quả đã công bố.
[ApiController]
[Authorize(Policy = AccountRoles.StudentRole)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/results")]
public sealed class MyResultController(ResultService service) : ControllerBase
{
    [HttpGet("mine")]
    public Task<MyResultDto[]> Mine(CancellationToken token) => service.MineAsync(token);
}