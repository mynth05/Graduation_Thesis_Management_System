using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ThesisManagement.Application.Progress;

namespace ThesisManagement.API.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/chats")]
public sealed class ChatController(ChatService service) : ControllerBase
{
    [HttpGet]
    public Task<RoomDto[]> List(CancellationToken token) => service.RoomsAsync(token);

    [HttpGet("{id:guid}/messages")]
    public Task<MessageDto[]> History(Guid id, CancellationToken token) => service.HistoryAsync(id, token);

    [HttpPost("{id:guid}/messages")]
    [RequestSizeLimit(110 * 1024 * 1024)]
    public async Task<MessageDto> Send(Guid id, [FromForm] string body, IFormFile? file, CancellationToken token)
    {
        await using var stream = file?.OpenReadStream();
        return await service.SendAsync(id, body, file is null ? null : new(file.FileName, file.ContentType, stream!), token);
    }

    [HttpGet("{id:guid}/messages/{messageId:guid}/file")]
    public async Task<IActionResult> Download(Guid id, Guid messageId, CancellationToken token)
    {
        var data = await service.DownloadAsync(id, messageId, token);
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(data.Bytes, data.File.ContentType, data.File.FileName);
    }
}
