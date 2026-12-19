using System.ComponentModel.DataAnnotations;

namespace SportHub.API.DTOs.User
{
    public class ChangePasswordRequest : IValidatableObject
    {
        [MaxLength(100)]
        public string? OldPassword { get; set; }

        [Required(ErrorMessage = "Vui lòng nhập mật khẩu mới.")]
        [MinLength(8, ErrorMessage = "Mật khẩu mới phải có ít nhất 8 ký tự.")]
        [MaxLength(100)]
        public string NewPassword { get; set; } = string.Empty;

        public string? ConfirmPassword { get; set; }

        public string? ConfirmNewPassword { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (ConfirmPassword == null && ConfirmNewPassword == null)
            {
                yield return new ValidationResult("Vui lòng xác nhận mật khẩu mới.", new[] { nameof(ConfirmPassword) });
            }
            if ((ConfirmPassword != null && ConfirmPassword != NewPassword) ||
                (ConfirmNewPassword != null && ConfirmNewPassword != NewPassword))
            {
                yield return new ValidationResult("Xác nhận mật khẩu không khớp.", new[]
                {
                    nameof(ConfirmPassword),
                    nameof(ConfirmNewPassword)
                });
            }
        }
    }
}
