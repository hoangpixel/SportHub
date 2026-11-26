namespace SportHub.API.DTOs.Support;

// Dedicated history projection. Never serialize event/user entities or change N3.1 contracts.
public sealed record SupportHistoryEventResponse(int Id, int ConversationId, int ActorUserId,
    string? ActorDisplayName, string EventType, string? OldStatus, string NewStatus,
    int? OldAssigneeId, int? NewAssigneeId, string? Note, DateTime CreatedAt);
