using System.ComponentModel.DataAnnotations;

namespace SportHub.API.DTOs.User
{
    public class UpdateProfileRequest
    {
        [MaxLength(150)]
        public string? FullName { get; set; }

        [MaxLength(20)]
        public string? Phone { get; set; }

        [MaxLength(20)]
        public string? Gender { get; set; }

        public DateTime? DateOfBirth { get; set; }

        [SportHub.API.Helpers.ImageUrl]
        [MaxLength(500)]
        public string? AvatarUrl { get; set; }

        [MaxLength(255)]
        public string? Address { get; set; }

        [MaxLength(100)]
        public string? City { get; set; }
    }
}
