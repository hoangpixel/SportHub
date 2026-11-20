using System.ComponentModel.DataAnnotations;

namespace SportHub.API.DTOs.Role
{
    public class UpdateRolePermissionsRequest
    {
        [Required]
        public List<string> Permissions { get; set; } = new();
        public List<string>? ExpectedPermissions { get; set; }
    }

    public class CreateRoleRequest
    {
        [Required]
        [MaxLength(50)]
        public string Name { get; set; } = string.Empty;

        [MaxLength(255)]
        public string? Description { get; set; }

        public List<string> Permissions { get; set; } = new();
    }
}
