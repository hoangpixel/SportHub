using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using SportHub.API.Controllers;
using SportHub.API.Helpers;
using Xunit;

namespace SportHub.API.Tests;

public class PermissionPolicyTests
{
    [Theory]
    [InlineData("OWNER", null, false)]
    [InlineData("OWNER", Permissions.ViewCourts, false)]
    [InlineData("OWNER", Permissions.ManageOwnCourts, true)]
    [InlineData("ADMIN", null, false)]
    [InlineData("ADMIN", Permissions.ManageOwnCourts, true)]
    public async Task OwnerAndAdminNeedExplicitPermission(string role, string? permission, bool expected)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPermissionPolicies();
        await using var provider = services.BuildServiceProvider();
        var claims = new List<Claim> { new(ClaimTypes.Role, role) };
        if (permission != null) claims.Add(new("permission", permission));
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        var result = await provider.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, null, Permissions.ManageOwnCourts);
        Assert.Equal(expected, result.Succeeded);
    }

    [Fact]
    public async Task AnonymousCannotUsePermissionClaims()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPermissionPolicies();
        await using var provider = services.BuildServiceProvider();
        var user = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("permission", Permissions.ManageOwnCourts) }));
        Assert.False((await provider.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, null, Permissions.ManageOwnCourts)).Succeeded);
    }

    [Theory]
    [InlineData("OWNER", null, false)]
    [InlineData("OWNER", Permissions.ViewVenues, false)]
    [InlineData("OWNER", Permissions.UpdateOwnVenue, true)]
    [InlineData("ADMIN", null, false)]
    [InlineData("ADMIN", Permissions.UpdateOwnVenue, true)]
    public async Task VenueDirectoryRequiresDocumentedPermission(string role, string? permission, bool expected)
    {
        var attribute = Assert.Single(typeof(VenueStaffController).GetMethod(nameof(VenueStaffController.FindPeople))!
            .GetCustomAttributes(typeof(AuthorizeAttribute), true).Cast<AuthorizeAttribute>());
        Assert.Equal(Permissions.UpdateOwnVenue, attribute.Policy);
        var services = new ServiceCollection();
        services.AddLogging(); services.AddPermissionPolicies();
        await using var provider = services.BuildServiceProvider();
        var claims = new List<Claim> { new(ClaimTypes.Role, role) };
        if (permission != null) claims.Add(new("permission", permission));
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        Assert.Equal(expected, (await provider.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, null, attribute.Policy!)).Succeeded);
    }

    [Theory]
    [InlineData(nameof(CourtsController.CreateCourt))]
    [InlineData(nameof(CourtsController.UpdateCourt))]
    [InlineData(nameof(CourtsController.ToggleCourtStatus))]
    [InlineData(nameof(CourtsController.UpdateCourtSchedule))]
    [InlineData(nameof(CourtsController.UpdateCourtPrices))]
    [InlineData(nameof(CourtsController.AutoGenerateCourtPrices))]
    public void CourtMutationsRequireManageOwnCourts(string method)
    {
        var attributes = typeof(CourtsController).GetMethod(method)!.GetCustomAttributes(typeof(AuthorizeAttribute), true).Cast<AuthorizeAttribute>();
        Assert.Equal(Permissions.ManageOwnCourts, Assert.Single(attributes).Policy);
    }
}
