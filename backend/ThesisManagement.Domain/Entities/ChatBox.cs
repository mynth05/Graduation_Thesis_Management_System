namespace ThesisManagement.Domain.Entities;

public sealed class Message : Entity
{
    private Message() { }

    internal Message(User sender, string body, DateTimeOffset sentAt, FileRef? attachment)
    {
        SenderId = sender.Id;
        Body = Required(body);
        SentAt = sentAt;
        Attachment = attachment;
    }

    public FileRef? Attachment { get; private set; }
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

    public string GetStudentName() => _thesis.Student.FullName;
    public string GetRoundName() => $"{_thesis.Round.Name} · {_thesis.Round.AcademicYear}";
    public Guid GetThesisId() => _thesis.Id;
    public bool IsClosed(DateTimeOffset now) => _thesis.Round.IsClosed(now);
    public Guid LecturerId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public void CheckMember(User user)
    {
        user.RequireActive();
        if (user.Id != _thesis.Student.Id && user.Id != LecturerId)
            throw new UnauthorizedAccessException();
    }

    public IReadOnlyList<Message> Read(User user)
    {
        CheckMember(user);
        return _messages.OrderBy(m => m.SentAt).ThenBy(m => m.Id).ToList().AsReadOnly();
    }

    public Message Send(User sender, string body, DateTimeOffset now, FileRef? attachment = null)
    {
        CheckMember(sender);
        _thesis.Round.RequireOpen(now);
        Ensure(now >= CreatedAt, "Message predates chat.");
        var message = new Message(sender, body, now, attachment);
        _messages.Add(message);
        return message;
    }
}
