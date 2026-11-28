namespace SportHub.API.DTOs;

using System.ComponentModel.DataAnnotations;
using SportHub.API.Enums;

public class UpdateStatusRequest
{
    [Required, EnumDataType(typeof(ConversationStatus))]
    public ConversationStatus? Status { get; set; }
    [Required, Range(0, long.MaxValue)] public long? ExpectedVersion { get; set; }
    [StringLength(500)] public string? Reason { get; set; }
}
