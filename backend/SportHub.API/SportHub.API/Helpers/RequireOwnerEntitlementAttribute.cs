using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using SportHub.API.Services;

namespace SportHub.API.Helpers;

[AttributeUsage(AttributeTargets.Method)]
public sealed class RequireOwnerEntitlementAttribute : Attribute, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var user = context.HttpContext.User;
        if (!VenueAccess.IsAdmin(user) && VenueAccess.HasRole(user, "OWNER"))
        {
            var scope = context.HttpContext.RequestServices.GetRequiredService<IContractVenueScope>();
            if (VenueAccess.UserId(user) is not int owner ||
                !await scope.OwnerEntitled(owner, DateTime.UtcNow, context.HttpContext.RequestAborted))
            {
                context.Result = new ObjectResult(new
                {
                    message = "Chủ cơ sở chưa có kỳ phí nền tảng còn hiệu lực."
                })
                {
                    StatusCode = 403
                };
                return;
            }
        }

        await next();
    }
}
