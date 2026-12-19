using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using SportHub.API.Exceptions;

namespace SportHub.API.Helpers;

// Opt in on this module's controllers; preserve other modules' error behavior.
public sealed class ApiExceptionFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        var status = context.Exception switch
        {
            TournamentException exception => exception.StatusCode,
            ArgumentException => StatusCodes.Status400BadRequest,
            ConflictException => StatusCodes.Status409Conflict,
            Services.SeasonAdminForbiddenException => StatusCodes.Status403Forbidden,
            Services.PasswordResetFault fault => fault.Status,
            KeyNotFoundException => StatusCodes.Status404NotFound,
            _ => 0
        };
        if (status == 0)
        {
            return;
        }
        context.Result = new ObjectResult(new
        {
            message = context.Exception.Message
        })
        {
            StatusCode = status
        };
        context.ExceptionHandled = true;
    }
}
