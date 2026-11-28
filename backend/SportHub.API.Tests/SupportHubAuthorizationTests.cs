using System.Security.Claims;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class SupportHubAuthorizationTests : SupportPolicyFixture
{
    [Theory]
    [InlineData(false, true, false, false)]
    [InlineData(true, false, false, false)]
    [InlineData(true, true, true, false)]
    [InlineData(true, true, false, true)]
    public async Task ActualHubConnectionAdmissionRejectsAnonymousDisabledExpiredAndAcceptsCurrent(bool enabled, bool authenticated, bool expired, bool accepted)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> {
            ["SupportRealtime:Enabled"] = enabled.ToString(), ["Jwt:Key"] = new string('x', 64) }).Build();
        (await Db.Users.FindAsync(100))!.PasswordHash = "fixture"; await Save();
        var jwt = new JwtHelper(config); var user = await Db.Users.FindAsync(100);
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[] {
            new Claim(ClaimTypes.NameIdentifier, "100"), new Claim("credential_version", jwt.CredentialVersion(user!)),
            new Claim("exp", expired ? "0" : long.MaxValue.ToString())
        }, authenticated ? "fixture" : null));
        var registry = new SupportConnections(); var context = new Caller(principal);
        var hub = new SupportHub(registry, Db, jwt, new(Db, Policy), config) { Context = context };
        await hub.OnConnectedAsync();
        Assert.Equal(accepted, registry.ForUser(100).Length == 1); Assert.Equal(!accepted, context.Aborted);
        await hub.OnDisconnectedAsync(null); Assert.Empty(registry.ForUser(100));
    }

    [Fact]
    public async Task CustomerCannotAcknowledgeAnotherCustomersDelivery()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> { ["Jwt:Key"] = new string('x', 64) }).Build();
        (await Db.Users.FindAsync(101))!.PasswordHash = "fixture"; await Save();
        var jwt = new JwtHelper(config); var user = await Db.Users.FindAsync(101);
        var registry = new SupportConnections(); registry.Add(new("fixture", 101, jwt.CredentialVersion(user!), long.MaxValue));
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "101")], "fixture"));
        await Conversation(10); var m = new Message { Id = 20, ConversationId = 10, SenderId = 1 };
        var o = new SupportNotificationOutbox { Message = m, ConversationId = 10, EventId = new string('a', 32) };
        Db.Add(new SupportNotificationDelivery { Outbox = o, MessageId = 20, RecipientUserId = 100, Channel = "REALTIME", Status = "AWAITING_ACK" }); await Save();
        var hub = new SupportHub(registry, Db, jwt, new(Db, Policy), config) { Context = new Caller(principal) };
        await hub.Acknowledge(new string('a', 32));
        Assert.Equal("AWAITING_ACK", (await Db.Set<SupportNotificationDelivery>().SingleAsync()).Status);
    }
    private sealed class Caller(ClaimsPrincipal principal) : HubCallerContext
    {
        public bool Aborted;
        public override string ConnectionId => "fixture";
        public override string? UserIdentifier => principal.FindFirstValue(ClaimTypes.NameIdentifier);
        public override ClaimsPrincipal User => principal;
        public override IDictionary<object, object?> Items { get; } = new Dictionary<object, object?>();
        public override IFeatureCollection Features { get; } = new FeatureCollection();
        public override CancellationToken ConnectionAborted => default;
        public override void Abort() => Aborted = true;
    }
}
