using System.Data.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SportHub.API.Services.Assistant;

namespace SportHub.API.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/assistant")]
[EnableRateLimiting(AssistantRegistration.RatePolicy)]
[RequestSizeLimit(4096)]
public sealed class AssistantController(
    AssistantOptions options,
    AssistantFaq faq,
    AssistantSearch search,
    ILogger<AssistantController> logger) : ControllerBase
{
    [HttpGet("status")]
    [DisableRateLimiting]
    public IActionResult Status() => Ok(new { enabled = options.Enabled });

    [HttpPost("faq")]
    public Task<IActionResult> Faq(AssistantFaqRequest request, CancellationToken token) =>
        RunAsync(() => faq.AnswerAsync(AssistantText.RequireQuestion(request.Question), token, request.ConversationId));

    [HttpPost("search")]
    public Task<IActionResult> Search(AssistantSearchRequest request, CancellationToken token) =>
        RunAsync(() => search.SearchAsync(request, token));

    private async Task<IActionResult> RunAsync<T>(Func<Task<T>> action)
    {
        if (!options.Enabled)
        {
            return StatusCode(503, new AssistantError("AI_DISABLED", "Trợ lý AI đang tắt trong phiên này."));
        }
        try
        {
            return Ok(await action());
        }
        catch (AssistantException failure)
        {
            return StatusCode(failure.Status, new AssistantError(failure.Code, failure.Message));
        }
        catch (DbException)
        {
            logger.LogWarning("Assistant could not read SportHub data");
            return StatusCode(503, new AssistantError("AI_DATA_UNAVAILABLE",
                "Chưa đọc được dữ liệu SportHub. Vui lòng thử lại hoặc dùng bộ lọc thường."));
        }
    }
}

public sealed record AssistantFaqRequest(string? Question, string? ConversationId = null);
