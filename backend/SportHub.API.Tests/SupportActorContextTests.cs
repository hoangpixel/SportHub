using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class SupportActorContextTests
{
    [Theory]
    [InlineData(null, true)][InlineData("abc", true)][InlineData("0", true)][InlineData("-1", true)]
    [InlineData("2147483648", true)][InlineData("7", false)]
    public void IdentityRequiresAuthenticatedPrincipalAndPositiveContractClaim(string? value, bool authenticated)
    {
        using var db = Context(); var http = Http(value, authenticated);
        Assert.Throws<SupportAuthenticationRequiredException>(() => new SupportActorContext(http, db).RequireActorId());
    }
    [Fact]
    public void MissingContextDuplicateIdsAndSubOnlyAreDenied()
    {
        using var db = Context();
        Assert.Throws<SupportAuthenticationRequiredException>(() => new SupportActorContext(new HttpContextAccessor(), db).RequireActorId());
        var http = Http("7"); ((ClaimsIdentity)http.HttpContext!.User.Identity!).AddClaim(new(ClaimTypes.NameIdentifier, "8"));
        Assert.Throws<SupportAuthenticationRequiredException>(() => new SupportActorContext(http, db).RequireActorId());
        http.HttpContext.User = new(new ClaimsIdentity([new Claim("sub", "7")], "fixture"));
        Assert.Throws<SupportAuthenticationRequiredException>(() => new SupportActorContext(http, db).RequireActorId());
    }
    [Fact]
    public async Task CapabilitiesAreNotTrustedAndAccountStatusIsReloadedDespiteTracking()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using var db = new AppDbContext(options); db.Users.Add(new User { Id = 7, Username = "fixture", Email = "actor@example.invalid" }); await db.SaveChangesAsync();
        var http = Http("7"); var identity = (ClaimsIdentity)http.HttpContext!.User.Identity!;
        identity.AddClaim(new(ClaimTypes.Role, "ADMIN")); identity.AddClaim(new("permission", "MANAGE_SUPPORT"));
        var actor = new SupportActorContext(http, db);
        Assert.Equal(7, await actor.RequireActiveActorIdAsync());
        using (var writer = new AppDbContext(options)) { (await writer.Users.FindAsync(7))!.Status = UserStatus.Inactive; await writer.SaveChangesAsync(); }
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => actor.RequireActiveActorIdAsync());
        http.HttpContext.User = Http("8").HttpContext!.User;
        Assert.Equal(8, actor.RequireActorId()); // No constructor/request-wide identity cache.
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => actor.RequireActiveActorIdAsync());
    }
    private static AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private static HttpContextAccessor Http(string? id, bool authenticated = true) => new()
    { HttpContext = new DefaultHttpContext { User = new(new ClaimsIdentity(id is null ? [] : new[] { new Claim(ClaimTypes.NameIdentifier, id) }, authenticated ? "fixture" : null)) } };
}
