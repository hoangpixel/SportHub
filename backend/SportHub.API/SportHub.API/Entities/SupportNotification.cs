namespace SportHub.API.Entities;

public sealed class SupportNotificationOutbox
{
    public long Id { get; set; }
    public string EventId { get; set; } = Guid.NewGuid().ToString("N");
    public int MessageId { get; set; }
    public Message Message { get; set; } = null!;
    public int ConversationId { get; set; }
    public Conversation Conversation { get; set; } = null!;
    public string EventType { get; set; } = "SupportMessageCreated";
    public DateTime CreatedAt { get; set; }
    public string State { get; set; } = "PENDING";
}

public sealed class SupportNotificationDelivery
{
    public long Id { get; set; }
    public long OutboxId { get; set; }
    public SupportNotificationOutbox Outbox { get; set; } = null!;
    public int MessageId { get; set; }
    public int RecipientUserId { get; set; }
    public string Channel { get; set; } = "";
    public string Status { get; set; } = "PENDING";
    public int Attempts { get; set; }
    public DateTime NextAttemptAt { get; set; }
    public string? LeaseOwner { get; set; }
    public DateTime? LeaseExpiresAt { get; set; }
    public string? LastError { get; set; }
}
