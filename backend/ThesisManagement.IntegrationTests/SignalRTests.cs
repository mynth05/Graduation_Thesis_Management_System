using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using ThesisManagement.Application.Progress;

namespace ThesisManagement.IntegrationTests;

public sealed partial class AuthenticationApiTests
{
    private async Task<HubConnection> ConnectAsync(string role)
    {
        var login = await LoginAsync(role);
        var connection = new HubConnectionBuilder().WithUrl("https://localhost/hubs/chat", options =>
        {
            options.Transports = HttpTransportType.LongPolling;
            options.HttpMessageHandlerFactory = _ => _factory!.Server.CreateHandler();
            options.AccessTokenProvider = () => Task.FromResult<string?>(login.AccessToken);
        }).Build();
        await connection.StartAsync();
        return connection;
    }

    [MySqlFact]
    public async Task HubRejectsAdminAndStreamsFileOnlyToRoomMembersAfterCommit()
    {
        var (_, room) = await SeedThesisAsync();
        await using var admin = await ConnectAsync("Admin");
        await Assert.ThrowsAsync<HubException>(() => admin.InvokeAsync("Join", room));
        await Assert.ThrowsAsync<HubException>(() => admin.InvokeAsync<MessageDto[]>("History", room));
        await Assert.ThrowsAsync<HubException>(() => admin.InvokeAsync<MessageDto>("Send", room, "bad"));
        await using var lecturer = await ConnectAsync("Lecturer");
        await lecturer.InvokeAsync("Join", room);
        var changed = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var handler = lecturer.On<Guid>("ChatChanged", id => changed.TrySetResult(id));
        await using var student = await ConnectAsync("Student");
        await student.InvokeAsync("Join", room);
        static async IAsyncEnumerable<byte[]> Parts()
        {
            yield return "first"u8.ToArray();
            await Task.Yield();
            yield return "second"u8.ToArray();
        }
        var message = await student.InvokeAsync<MessageDto>("SendFile", room, "chat", "notes.txt", "text/plain", Parts());
        Assert.Equal(room, await changed.Task.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(message.Id, Assert.Single(await lecturer.InvokeAsync<MessageDto[]>("History", room)).Id);
        Assert.Equal("firstsecond", await _client.GetStringAsync($"/api/chats/{room}/messages/{message.Id}/file"));
    }
}
