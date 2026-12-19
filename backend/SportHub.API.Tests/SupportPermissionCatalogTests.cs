using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using SportHub.API.Data.Seed;
using SportHub.API.Helpers;
using Xunit;

namespace SportHub.API.Tests;

public sealed class SupportPermissionCatalogTests
{
    [Theory]
    [InlineData("VIEW_GENERAL_SUPPORT")][InlineData("MANAGE_GENERAL_SUPPORT")]
    public void GeneralCodesExistOnceWithMeaningfulCatalogDescriptions(string code)
    {
        Assert.Contains(code, new[] { Permissions.ViewGeneralSupport, Permissions.ManageGeneralSupport });
        Assert.Single(Permissions.All, p => p == code);
        Assert.True(PermissionCatalog.Definitions.TryGetValue(code, out var definition));
        Assert.Equal("Support", definition.Module); Assert.True(definition.Description.Length > 30);
        PermissionCatalog.Validate();
    }
    [Theory]
    [InlineData("STAFF")][InlineData("OWNER")]
    public void GeneralPermissionsAreNotAddedToRoleDefaults(string role)
    {
        Assert.DoesNotContain(Permissions.ViewGeneralSupport, DefaultRolePermissions.Matrix[role]);
        Assert.DoesNotContain(Permissions.ManageGeneralSupport, DefaultRolePermissions.Matrix[role]);
    }
    [Fact]
    public void OriginalPermissionCodesAndRoleDefaultsMatchBaselinePlusExplicitGrants()
    {
        // Baseline fingerprints from approved commit 8e602a2; no Git/process/config reads in tests.
        var oldCodes = Permissions.All.Except(new[] { Permissions.ViewGeneralSupport, Permissions.ManageGeneralSupport, Permissions.DeleteTournaments, Permissions.ManageOpenPlayParticipants }).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(43, oldCodes.Length);
        Assert.Equal("E35345170D73140FA4DC39E6E843AA21BAFB582582624D5F760B5B08E762D52B", Hash(string.Join('\n', oldCodes)));
        // Pin the original defaults while separately requiring develop's explicit ADMIN=All policy.
        Assert.Equal(Permissions.All.Order(), DefaultRolePermissions.Matrix["ADMIN"].Order());
        var ownerAdditions = new[] { Permissions.ManageTournaments, Permissions.ManageBookings,
            Permissions.ManageOpenPlayParticipants, Permissions.ModerateReviews };
        Assert.All(ownerAdditions, permission => Assert.Contains(permission, DefaultRolePermissions.Matrix["OWNER"]));
        var additions = new[] { Permissions.ViewGeneralSupport, Permissions.ManageGeneralSupport, Permissions.DeleteTournaments, Permissions.ManageRankSeasons, Permissions.FinalizeRankSeasons, Permissions.ManageOpenPlayParticipants };
        foreach (var role in new[] { "ADMIN", "OWNER", "STAFF" })
            Assert.Contains(Permissions.ManageOpenPlayParticipants, DefaultRolePermissions.Matrix[role]);
        Assert.DoesNotContain(Permissions.ManageOpenPlayParticipants, DefaultRolePermissions.Matrix["USER"]);
        var defaults = DefaultRolePermissions.Matrix.Select(kv =>
        {
            var baseline = kv.Key switch
            {
                "ADMIN" => kv.Value.Except(additions),
                "OWNER" => kv.Value.Except(ownerAdditions),
                "STAFF" => kv.Value.Except([Permissions.ManageOpenPlayParticipants]),
                _ => kv.Value
            };
            return kv.Key + ":" + string.Join(',', baseline.Order(StringComparer.Ordinal));
        }).Order(StringComparer.Ordinal);
        Assert.Equal("A57AED3298B6C934EB379245E907E0134DA1ECA3E511F5911667566111CAAA53", Hash(string.Join('\n', defaults)));
        Assert.Equal(Permissions.All.Length, Permissions.All.Distinct(StringComparer.Ordinal).Count());
    }
    [Theory]
    [InlineData("VIEW_GENERAL_SUPPORT")][InlineData("MANAGE_GENERAL_SUPPORT")]
    public async Task ExistingPolicyRegistrationRecognizesNewCodesWithoutSeeding(string permission)
    {
        var services = new ServiceCollection(); services.AddLogging(); services.AddPermissionPolicies();
        await using var provider = services.BuildServiceProvider();
        var policies = provider.GetRequiredService<IAuthorizationPolicyProvider>();
        Assert.NotNull(await policies.GetPolicyAsync(permission));
        var authorization = provider.GetRequiredService<IAuthorizationService>();
        var granted = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("permission", permission) }, "fixture"));
        var denied = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.Role, "STAFF") }, "fixture"));
        Assert.True((await authorization.AuthorizeAsync(granted, null, permission)).Succeeded);
        Assert.False((await authorization.AuthorizeAsync(denied, null, permission)).Succeeded);
    }
    private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
