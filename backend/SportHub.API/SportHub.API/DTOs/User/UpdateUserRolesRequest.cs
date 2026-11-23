using System.ComponentModel.DataAnnotations;

namespace SportHub.API.DTOs.User
{
    public class UpdateUserRolesRequest
    {
        [Required]
        public List<string> Roles { get; set; } = new();
        public List<string>? ExpectedRoles { get; set; }
    }
}
