namespace SportHub.API.DTOs;

using System.ComponentModel.DataAnnotations;
using SportHub.API.Enums;

public class UpdateStatusRequest
{
    [Required]
    public ConversationStatus Status { get; set; }
}