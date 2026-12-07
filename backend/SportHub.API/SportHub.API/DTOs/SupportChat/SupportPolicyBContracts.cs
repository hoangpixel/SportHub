using System.ComponentModel.DataAnnotations;

namespace SportHub.API.DTOs.Support;

// Canonical contracts for future endpoints; existing DTOs/routes stay unchanged in N3.1.
public class CreateSupportConversationRequest
{
    [Required, StringLength(200)] public string Subject { get; set; } = "";
    [Required, StringLength(10000)] public string InitialMessage { get; set; } = "";
    // No actor, resource scope, assignee or status supplied by the customer.
}
public sealed class CreateStaffSupportConversationRequest : CreateSupportConversationRequest
{
    [Range(1, int.MaxValue)] public int CustomerUserId { get; set; }
    [Range(1, int.MaxValue)] public int? VenueId { get; set; }
}
public sealed class SendSupportMessageRequest
{
    [Required, StringLength(10000)] public string Content { get; set; } = "";
    [Required, Range(0, long.MaxValue)] public long? ExpectedVersion { get; set; }
}
public sealed class AssignSupportConversationRequest
{
    [Range(1, int.MaxValue)] public int StaffId { get; set; }
    [StringLength(500)] public string? Reason { get; set; }
    [Required, Range(0, long.MaxValue)] public long? ExpectedVersion { get; set; }
}
public sealed class UpdateSupportConversationStatusRequest
{
    [Required, RegularExpression("OPEN|RESOLVED|CLOSED")] public string Status { get; set; } = "";
    [StringLength(500)] public string? Reason { get; set; }
    [Required, Range(0, long.MaxValue)] public long? ExpectedVersion { get; set; }
}
public sealed class SupportContactGrantRequest : IValidatableObject
{
    [Range(1, int.MaxValue)] public int OperatorId { get; set; }
    [Range(1, int.MaxValue)] public int CustomerUserId { get; set; }
    [Range(1, int.MaxValue)] public int? VenueId { get; set; }
    [Range(1, int.MaxValue)] public int? TournamentId { get; set; }
    [Required, StringLength(500)] public string Reason { get; set; } = "";
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (VenueId.HasValue && TournamentId.HasValue)
        {
            yield return new("Choose one venue or tournament scope.", [nameof(VenueId), nameof(TournamentId)]);
        }
    }
}
public sealed class SupportPageRequest
{
    [Range(1, int.MaxValue)] public int Page { get; set; } = 1;
    [Range(1, 100)] public int PageSize { get; set; } = 20;
    [StringLength(100)] public string? Keyword { get; set; }
    [RegularExpression("OPEN|RESOLVED|CLOSED")] public string? Status { get; set; }
}
public sealed record SupportUserSummary(
    int Id,
    string Username,
    string? FullName,
    string? AvatarUrl,
    IReadOnlyList<string> Roles);
public sealed record SupportConversationResponse(
    int Id, SupportUserSummary Customer, SupportUserSummary? AssignedStaff, string? Subject,
    string Status, int? VenueId, int? TournamentId, int? InitiatedByUserId,
    DateTime CreatedAt, DateTime UpdatedAt, DateTime? LastMessageAt,
    DateTime? AssignedAt, DateTime? ResolvedAt, DateTime? ClosedAt, long Version);
public sealed record SupportMessageResponse(int Id, int ConversationId, SupportUserSummary Sender,
    string Content, DateTime SentAt, DateTime? EditedAt)
{
    public string MessageType => "TEXT"; // All messages public; no private-note flag.
}
public sealed record SupportEventResponse(int Id, int ConversationId, SupportUserSummary Actor,
    string EventType, string? OldStatus, string NewStatus, int? OldAssigneeId, int? NewAssigneeId,
    string? Note, DateTime CreatedAt);
