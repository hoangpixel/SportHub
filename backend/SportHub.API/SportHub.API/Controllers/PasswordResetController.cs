using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

[ApiController, Route("api/auth/password-reset"), PasswordResetResponse]
public sealed class PasswordResetController(PasswordResetService service) : ControllerBase
{
    public class EmailInput
    {
        [Required, StringLength(150), EmailAddress] public string Email { get; set; } = "";
    }
    public sealed class VerifyInput : EmailInput
    {
        [Required, StringLength(36)] public string ChallengeId { get; set; } = "";
        [Required, RegularExpression("[0-9]{6}")] public string Otp { get; set; } = "";
    }
    public sealed class ResetInput : EmailInput
    {
        [Required, RegularExpression("[A-Za-z0-9_-]{43}")] public string ResetToken { get; set; } = "";
        [Required, StringLength(100, MinimumLength = 8)] public string NewPassword { get; set; } = "";
        [Required, StringLength(100, MinimumLength = 8)] public string ConfirmPassword { get; set; } = "";
    }
    // Only the actual connection address; arbitrary X-Forwarded-For headers are not a rate-limit identity.
    private string Ip => HttpContext.Connection.RemoteIpAddress?.MapToIPv6().ToString() ?? "unknown";
    [AllowAnonymous, HttpPost("request")]
    public async Task<IActionResult> RequestOtp(EmailInput input) =>
        StatusCode(202, await service.RequestAsync(input.Email, Ip));
    [AllowAnonymous, HttpPost("verify")]
    public async Task<IActionResult> Verify(VerifyInput input) =>
        Ok(await service.VerifyAsync(
        input.Email,
        input.ChallengeId,
        input.Otp,
        Ip));
    [AllowAnonymous, HttpPost("reset")]
    public async Task<IActionResult> Reset(ResetInput input)
    {
        await service.ResetAsync(input.Email, input.ResetToken, input.NewPassword, input.ConfirmPassword, Ip);
        return Ok(new { message = "Đặt lại mật khẩu thành công. Vui lòng đăng nhập lại." });
    }
}

// Runs before ApiController validation; malformed JSON/DTO errors never echo submitted secrets.
public sealed class PasswordResetResponseAttribute : Attribute, IResourceFilter, IActionFilter, IExceptionFilter, IOrderedFilter
{
    public int Order => int.MinValue;
    public void OnResourceExecuting(ResourceExecutingContext context) =>
        context.HttpContext.Response.Headers.CacheControl = "no-store";
    public void OnResourceExecuted(ResourceExecutedContext context) { }
    public void OnActionExecuting(ActionExecutingContext context)
    {
        if (!context.ModelState.IsValid)
        {
            context.Result = Failure(400);
        }
    }
    public void OnActionExecuted(ActionExecutedContext context) { }
    public void OnException(ExceptionContext context)
    {
        context.Result = Failure(context.Exception is PasswordResetFault fault ? fault.Status : 503);
        context.ExceptionHandled = true;
    }
    private static ObjectResult Failure(int status) => new(new
    {
        status,
        message = new PasswordResetFault(status).Message
    })
    {
        StatusCode = status
    };
}
