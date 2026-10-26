using SportHub.API.Enums;

namespace SportHub.API.DTOs;

public class ConversationDto
{
    public int Id { get; set; }

    public int CustomerId { get; set; }
    public string? CustomerName { get; set; }

    public int? AssignedStaffId { get; set; }
    public string? AssignedStaffName { get; set; }

    public ConversationStatus Status { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}