using System.ComponentModel.DataAnnotations;

namespace SportHub.API.DTOs.User
{
    public class UpdateUserStatusRequest
    {
        [Required]
        public string Status { get; set; } = string.Empty;
    }
}