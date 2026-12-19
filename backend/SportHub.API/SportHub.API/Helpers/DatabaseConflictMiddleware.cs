using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;

namespace SportHub.API.Helpers;

public class DatabaseConflictMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception exception) when (!context.Response.HasStarted && IsConflict(exception))
        {
            context.Response.StatusCode = StatusCodes.Status409Conflict;
            await context.Response.WriteAsJsonAsync(new
            {
                message = "Du lieu vua thay doi hoac dang duoc xu ly. Vui long tai lai va thu lai."
            });
        }
    }

    private static bool IsConflict(Exception exception) => exception is MySqlException { Number: 1062 or 1205 or 1213 }
        || exception is DbUpdateException { InnerException: MySqlException { Number: 1062 or 1205 or 1213 } };
}
