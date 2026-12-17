namespace ThesisManagement.Domain.Entities;

public sealed record AuditLog(Guid ResultId, Guid AdminId, ScoreType Type, Guid ExaminerId,
    decimal PreviousValue, decimal NewValue, string Reason, DateTimeOffset ChangedAt);

public sealed class Notification : Entity
{
    private Notification() { }

    public Notification(User recipient, NotificationType type, string body, DateTimeOffset createdAt)
    {
        if (!Enum.IsDefined(type)) throw new ArgumentOutOfRangeException(nameof(type));
        RecipientId = recipient.Id;
        Type = type;
        Body = Required(body);
        CreatedAt = createdAt;
    }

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
