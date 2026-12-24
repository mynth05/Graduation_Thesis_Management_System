namespace ThesisManagement.Domain.Entities;

public sealed record AuditLog(Guid ResultId, Guid AdminId, ScoreType Type, Guid ExaminerId,
    decimal PreviousValue, decimal NewValue, string Reason, DateTimeOffset ChangedAt);

public sealed class Notification : Entity
{
    private Notification() { }

    public Notification(User recipient, NotificationType type, string body, DateTimeOffset createdAt)
        : this(recipient.Id, type, body, createdAt) { }

    public Notification(Guid recipientId, NotificationType type, string body, DateTimeOffset createdAt, string? reminderKey = null)
    {
        if (recipientId == Guid.Empty) throw new ArgumentException(nameof(recipientId));
        if (!Enum.IsDefined(type)) throw new ArgumentOutOfRangeException(nameof(type));
        RecipientId = recipientId;
        ReminderKey = reminderKey;
        Type = type;
        Body = Required(body);
        CreatedAt = createdAt;
    }

    public string? ReminderKey { get; private set; }
    public Guid RecipientId { get; private set; }
    public NotificationType Type { get; private set; }
    public string Body { get; private set; } = null!;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ReadAt { get; private set; }

    public void MarkRead(User user, DateTimeOffset now)
    {
        user.RequireActive();
        if (user.Id != RecipientId) throw new UnauthorizedAccessException();
        Ensure(now >= CreatedAt, "Invalid read time.");
        ReadAt ??= now;
    }
}
