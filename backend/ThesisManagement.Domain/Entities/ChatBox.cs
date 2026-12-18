namespace ThesisManagement.Domain.Entities;

public sealed class Message : Entity
{
    private Message() { }

    internal Message(User sender, string body, DateTimeOffset sentAt)
    {
        SenderId = sender.Id;
        Body = Required(body);
        SentAt = sentAt;
    }

    public Guid SenderId { get; private set; }
    public string Body { get; private set; } = null!;
    public DateTimeOffset SentAt { get; private set; }
}

public sealed class ChatBox : Entity
{
    private ChatBox() { }

    private readonly List<Message> _messages = [];
    private Thesis _thesis = null!;

    internal ChatBox(Thesis thesis, Lecturer lecturer, DateTimeOffset createdAt)
    {
        _thesis = thesis;
        LecturerId = lecturer.Id;
        CreatedAt = createdAt;
    }

    public Guid LecturerId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private void CheckMember(User user)
    {
        user.RequireActive();
        if (user.Id != _thesis.Student.Id && user.Id != LecturerId)
            throw new UnauthorizedAccessException();
    }

    public IReadOnlyList<Message> Read(User user)
    {
        CheckMember(user);
        return _messages.ToList().AsReadOnly();
    }

    public void Send(User sender, string body, DateTimeOffset now)
    {
        CheckMember(sender);
        _thesis.Round.RequireOpen(now);
        Ensure(now >= CreatedAt, "Message predates chat.");
        _messages.Add(new Message(sender, body, now));
    }
}
