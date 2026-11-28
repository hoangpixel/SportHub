namespace SportHub.API.Entities;

// Workflow writes append-only events in N3.3; old/new assignee IDs are historical scalars.
public sealed class SupportConversationEvent
{
    public int Id { get; set; }
    public int ConversationId { get; set; }
    public Conversation? Conversation { get; set; }
    public int ActorUserId { get; set; }
    public string EventType { get; set; } = "";
    public string? OldStatus { get; set; }
    public string NewStatus { get; set; } = "";
    public int? OldAssigneeId { get; set; }
    public int? NewAssigneeId { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
}
