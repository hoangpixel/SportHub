using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using SportHub.API.Helpers;
using Xunit;

namespace SportHub.API.Tests;

public sealed class MergePermissionTests
{
    [Theory]
    [InlineData("OWNER", Permissions.ManageVouchers, false, true, false)]
    [InlineData("OWNER", Permissions.ModerateReviews, false, true, false)]
    [InlineData("ADMIN", Permissions.ManageVouchers, false, true, false)]
    [InlineData("ADMIN", Permissions.CreateBooking, false, true, false)]
    [InlineData("ADMIN", Permissions.RefundPayment, false, true, false)]
    [InlineData("ADMIN", Permissions.ModerateReviews, false, true, false)]
    [InlineData("ADMIN", Permissions.ManageOwnCourts, false, true, true)]
    [InlineData("ADMIN", Permissions.UpdateOwnVenue, false, true, true)]
    [InlineData("ADMIN", Permissions.OperateCourts, false, true, true)]
    [InlineData("ADMIN", Permissions.ManageOwnCourts, false, false, false)]
    [InlineData("USER", Permissions.ManageVouchers, false, true, false)]
    [InlineData("OWNER", Permissions.ManageOwnCourts, true, true, true)]
    [InlineData("ADMIN", Permissions.ManageVouchers, true, true, true)]
    [InlineData("STAFF", Permissions.ModerateReviews, true, true, true)]
    [InlineData("STAFF", Permissions.ModerateReviews, true, false, false)]
    public async Task PoliciesRequireTheExactPermissionAndAuthenticatedIdentity(
        string role, string permission, bool hasPermission, bool authenticated, bool allowed)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthorization(PermissionPolicies.Configure);
        using var provider = services.BuildServiceProvider();
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, "1"), new(ClaimTypes.Role, role) };
        if (hasPermission) claims.Add(new("permission", permission));
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticated ? "test" : null));
        var authorization = provider.GetRequiredService<IAuthorizationService>();
        Assert.Equal(allowed, (await authorization.AuthorizeAsync(user, null, permission)).Succeeded);
    }
}
