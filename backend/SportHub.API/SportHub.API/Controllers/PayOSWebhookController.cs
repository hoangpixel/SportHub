using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PayOS.Models.Webhooks;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/payments/payos/webhook")]
public sealed class PayOSWebhookController(PayOSPaymentService payments) : ControllerBase
{
    [HttpPost]
    [RequestSizeLimit(32768)]
    public async Task<IActionResult> Receive(Webhook webhook)
    {
        try
        {
            await payments.HandleWebhookAsync(webhook);
            return Ok(new { code = "00" });
        }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new
            {
                message = exception.Message
            });
        }
    }
}
