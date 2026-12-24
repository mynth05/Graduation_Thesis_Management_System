using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using ThesisManagement.Application.Authentication;
using ThesisManagement.Application.Progress;

namespace ThesisManagement.API;

[Authorize]
public sealed class ChatHub(ChatService chat, RequestUser user, IAccountVerifier verifier, FilePolicy limits)
    : Hub
{
    private async Task AuthenticateAsync()
    {
        var principal = Context.User!;
        if (!Guid.TryParse(principal.FindFirstValue("sub"), out var id)) throw new HubException("Phiên không hợp lệ.");
        var account = await verifier.FindActiveAsync(id, Context.ConnectionAborted);
        if (account is null || account.SessionVersion != principal.FindFirstValue("ver") ||
            AccountRoles.For(account.DomainUser) != principal.FindFirstValue("role"))
        {
            Context.Abort();
            throw new HubException("Phiên đã hết hiệu lực.");
        }
        user.Authenticate(account);
    }

    public async Task Join(Guid roomId)
    {
        await AuthenticateAsync();
        await chat.CheckAsync(roomId, Context.ConnectionAborted);
        await Groups.AddToGroupAsync(Context.ConnectionId, roomId.ToString("N"), Context.ConnectionAborted);
    }

    public Task Leave(Guid roomId) => Groups.RemoveFromGroupAsync(Context.ConnectionId, roomId.ToString("N"));

    public async Task<MessageDto[]> History(Guid roomId)
    {
        await AuthenticateAsync();
        return await chat.HistoryAsync(roomId, Context.ConnectionAborted);
    }

    public async Task<MessageDto> Send(Guid roomId, string body)
    {
        await AuthenticateAsync();
        return await chat.SendAsync(roomId, body, null, Context.ConnectionAborted);
    }

    public async Task<MessageDto> SendFile(Guid roomId, string body, string name, string mime,
        IAsyncEnumerable<byte[]> parts)
    {
        await AuthenticateAsync();
        await chat.CheckAsync(roomId, Context.ConnectionAborted);
        using var content = new MemoryStream();
        await foreach (var part in parts.WithCancellation(Context.ConnectionAborted))
        {
            if (part.Length == 0 || content.Length + part.Length > limits.ChatBytes)
                throw new HubException("Khối dữ liệu không hợp lệ hoặc vượt dung lượng.");
            content.Write(part);
        }
        content.Position = 0;
        await AuthenticateAsync();
        return await chat.SendAsync(roomId, body, new Upload(name, mime, content), Context.ConnectionAborted);
    }
}

internal sealed class SubjectIdentifier : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection) => connection.User?.FindFirstValue("sub");
}

internal sealed class LiveNotices(IHubContext<ChatHub> hub, ILogger<LiveNotices> log) : IProgressObserver
{
    public async Task AfterCommitAsync(ProgressEvent change)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await hub.Clients.User(change.Notice.RecipientId.ToString()).SendAsync("NotificationsChanged", timeout.Token);
            if (change.RoomId is Guid room)
                await hub.Clients.Group(room.ToString("N")).SendAsync("ChatChanged", room, timeout.Token);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Không phát được tín hiệu cho thông báo đã lưu {Id}", change.Notice.Id);
        }
    }
}
