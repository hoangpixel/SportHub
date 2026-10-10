using System.ComponentModel.DataAnnotations;

namespace SportHub.API.DTOs.User
{
    public class ChangePasswordRequest
    {
        [Required(ErrorMessage = "Vui lòng nhập mật khẩu hiện tại.")]
        public string OldPassword { get; set; } = string.Empty;

        [Required(ErrorMessage = "Vui lòng nhập mật khẩu mới.")]
        [MinLength(6, ErrorMessage = "Mật khẩu mới phải có ít nhất 6 ký tự.")]
        [MaxLength(100)]
        public string NewPassword { get; set; } = string.Empty;

        public string? ConfirmPassword { get; set; }

        public string? ConfirmNewPassword { get; set; }
    }
}