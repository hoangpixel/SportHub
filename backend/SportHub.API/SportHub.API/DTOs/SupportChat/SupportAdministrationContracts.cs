using System.ComponentModel.DataAnnotations;

namespace SportHub.API.DTOs.Support;

// Legacy self-assignment never accepts a target identity. Both routes require a client version.
public sealed class ClaimSupportConversationRequest
{
    [Required, Range(0, long.MaxValue)] public long? ExpectedVersion { get; set; }
    [StringLength(500)] public string? Reason { get; set; }
}
