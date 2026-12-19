using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using SportHub.API.Exceptions;

namespace SportHub.API.Helpers;

public sealed class TeamExceptionFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        var (status, message) = context.Exception switch
        {
            TeamException exception => (exception.StatusCode, exception.Message),
            Azure.RequestFailedException => (502, "Không thể lưu logo vào Azure Storage. Vui lòng thử lại."),
            IOException => (503, "Không thể lưu logo. Vui lòng thử lại."),
            _ => (0, "")
        };
        if (status == 0)
        {
            return;
        }
        context.Result = new ObjectResult(new { message }) { StatusCode = status };
        context.ExceptionHandled = true;
    }
}
