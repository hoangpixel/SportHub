using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;

namespace SportHub.API.Helpers;

// Path segments (not loose prefixes): also protects authentication and result execution,
// which MVC exception filters cannot cover. No endpoint metadata/routing dependency.
public sealed class SupportExceptionMiddleware(
    RequestDelegate next,
    ILogger<SupportExceptionMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path;
        if (!(path.StartsWithSegments("/api/support") || path.StartsWithSegments("/api/staff/support")
            ||
              path.StartsWithSegments("/api/customer/conversations")
            || path.StartsWithSegments("/api/staff/conversations")))
        {
            await next(context);
            return;
        }

        try
        {
            await next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            context.Abort(); // A disconnected client is not an HTTP 500/confirmed failed mutation.
        }
        catch (Exception failure)
        {
            // Deliberately omit exception/message/stack, URL/query, headers, claims and request body.
            try
            {
                logger.LogError("Support request failed ({ExceptionType}); response started: {ResponseStarted}.",
                    failure.GetType().FullName, context.Response.HasStarted);
            }
            catch { /* Diagnostic failure must not bypass the Support response boundary. */ }
            if (context.Response.HasStarted || context.RequestAborted.IsCancellationRequested)
            {
                context.Abort(); // Never let an outer handler rewrite a partial response.
                return;
            }

            // Reuse the reviewed known-fault mapping; never unwrap unknown commit/quarantine errors.
            var exception = new ExceptionContext(new ActionContext(
                context,
                new RouteData(),
                new ActionDescriptor()), [])
            { Exception = failure };
            new SupportExceptionFilter().OnException(exception);
            var known = exception.Result as ObjectResult;
            context.Response.Clear();
            context.Response.StatusCode = known?.StatusCode ?? StatusCodes.Status500InternalServerError;
            try
            {
                await context.Response.WriteAsJsonAsync(known?.Value ?? new
                {
                    message = "Support request failed."
                },
                    cancellationToken: context.RequestAborted);
            }
            catch (Exception)
            {
                // A disconnect/transport failure while writing the safe response cannot become
                // a second response (or a broad global provider-conflict classification).
                context.Abort();
            }
        }
    }
}
