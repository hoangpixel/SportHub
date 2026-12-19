using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Exceptions;
using SportHub.API.Services;

namespace SportHub.API.Helpers;

// Opt-in on future Support controllers only; DI registration is NOT global activation.
public sealed class SupportExceptionFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        var response = context.Exception switch
        {
            SupportAuthenticationRequiredException => (401, "Authentication required."),
            SupportAccessDeniedException => (403, "Support access denied."),
            KeyNotFoundException => (404, "Support resource not found."),
            ArgumentException => (400, "Invalid Support request."),
            ConflictException or DbUpdateConcurrencyException => (409, "Support state conflict. Reload and retry."),
            SupportCommitOutcomeUnknownException => (503, "Support commit outcome is unknown. Do not replay automatically."),
            SupportTransactionUnavailableException => (503, "Support transaction unavailable."),
            _ => (0, "")
        };
        if (response.Item1 == 0)
        {
            return;
        }        // Never expose provider SQL, connection information or internal exception messages.
        context.Result = new ObjectResult(new { message = response.Item2 }) { StatusCode = response.Item1 };
        context.ExceptionHandled = true;
    }
}
