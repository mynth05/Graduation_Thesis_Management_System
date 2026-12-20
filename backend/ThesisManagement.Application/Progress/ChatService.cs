using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Application.Progress;

public sealed class ChatService(IProgressRepository repository, ICurrentUser current, TimeProvider clock,
    IPrivateFiles files, FilePolicy policy)
{
    private User Actor => RoundAccess.ActiveUser(current);

    public Task<RoomDto[]> RoomsAsync(CancellationToken token) =>
        repository.RoomsAsync(Actor.Id, clock.GetUtcNow(), token);

    private ChatBox Room(Thesis thesis, Guid id)
    {
        var room = thesis.Chat.Id == id ? thesis.Chat : thesis.ReviewerChat;
        if (room is null || room.Id != id) throw new KeyNotFoundException();
        room.CheckMember(Actor);
        return room;
    }

    public async Task CheckAsync(Guid id, CancellationToken token) =>
        Room(await repository.ReadAsync(id, true, token), id);

    private static MessageDto Describe(Message message) =>
        new(message.Id, message.SenderId, message.Body, message.SentAt, message.Attachment?.FileName);

    public async Task<MessageDto[]> HistoryAsync(Guid id, CancellationToken token) =>
        Room(await repository.ReadAsync(id, true, token), id).Read(Actor).Select(Describe).ToArray();

    public async Task<Download> DownloadAsync(Guid id, Guid messageId, CancellationToken token)
    {
        var room = Room(await repository.ReadAsync(id, true, token), id);
        var file = room.Read(Actor).SingleOrDefault(m => m.Id == messageId)?.Attachment
            ?? throw new KeyNotFoundException();
        return await files.ReadAsync(file, token);
    }

    public async Task<MessageDto> SendAsync(Guid id, string text, Upload? input, CancellationToken token)
    {
        await CheckAsync(id, token);
        var file = input is null ? null : await files.StageAsync(input, policy.ChatBytes, false, token);
        return await repository.ChangeAsync<MessageDto>(id, true, thesis =>
        {
            var room = Room(thesis, id);
            var now = clock.GetUtcNow();
            var message = room.Send(Actor, text, now, file);
            var recipient = Actor.Id == room.LecturerId ? thesis.Student.Id : room.LecturerId;
            return (Describe(message), new(new Notification(recipient, NotificationType.Chat,
                $"Có tin nhắn mới trong phòng {id}.", now), id));
        }, token);
    }
}
