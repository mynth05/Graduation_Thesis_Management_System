using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThesisManagement.Application.Authentication;
using ThesisManagement.Application.Progress;

namespace ThesisManagement.API.Controllers;

public sealed record CommentInput(string? Content);

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/theses")]
public sealed class ProgressController(ProgressService service) : ControllerBase
{
    [HttpGet]
    public Task<ThesisItem[]> List(CancellationToken token) => service.ListAsync(token);

    [HttpGet("~/api/notifications")]
    public Task<NoticeDto[]> Notices(CancellationToken token) => service.NoticesAsync(token);

    [HttpPut("~/api/notifications/{id:guid}/read")]
    public async Task<IActionResult> MarkRead(Guid id, CancellationToken token)
    {
        await service.MarkReadAsync(id, token);
        return NoContent();
    }

    [HttpGet("{id:guid}")]
    public Task<ThesisDto> Get(Guid id, CancellationToken token) => service.GetAsync(id, token);

    [HttpGet("{id:guid}/published")]
    [Authorize(Policy = AccountRoles.StudentRole)]
    public Task<StudentOutcome> Published(Guid id, CancellationToken token) => service.PublishedAsync(id, token);

    [HttpPost("{id:guid}/stages/{number:int}/submissions")]
    [Authorize(Policy = AccountRoles.StudentRole)]
    [RequestSizeLimit(110 * 1024 * 1024)]
    public async Task<VersionDto> Submit(Guid id, int number, [FromForm] string summary, IFormFile file,
        CancellationToken token)
    {
        await using var stream = file.OpenReadStream();
        return await service.SubmitAsync(id, number, summary, new(file.FileName, file.ContentType, stream), token);
    }

    [HttpPost("{id:guid}/final")]
    [Authorize(Policy = AccountRoles.StudentRole)]
    [RequestSizeLimit(110 * 1024 * 1024)]
    public async Task<VersionDto> Final(Guid id, [FromForm] string title, IFormFile file, CancellationToken token)
    {
        await using var stream = file.OpenReadStream();
        return await service.SubmitAsync(id, null, title, new(file.FileName, file.ContentType, stream), token);
    }

    [HttpGet("{id:guid}/submissions/{versionId:guid}/file")]
    public async Task<IActionResult> Download(Guid id, Guid versionId, CancellationToken token)
    {
        var data = await service.DownloadAsync(id, versionId, token);
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(data.Bytes, data.File.ContentType, data.File.FileName);
    }

    [HttpPut("{id:guid}/stages/{number:int}/draft")]
    [Authorize(Policy = AccountRoles.LecturerRole)]
    public Task<CommentDto> Draft(Guid id, int number, CommentInput input, CancellationToken token) =>
        service.CommentAsync(id, number, input.Content, false, token);

    [HttpPost("{id:guid}/stages/{number:int}/publish")]
    [Authorize(Policy = AccountRoles.LecturerRole)]
    public Task<CommentDto> Publish(Guid id, int number, CommentInput input, CancellationToken token) =>
        service.CommentAsync(id, number, input.Content, true, token);
}
