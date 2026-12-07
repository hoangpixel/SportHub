using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Enums;
using SportHub.API.Helpers;

namespace SportHub.API.Services;

public sealed record SupportConnection(string Id, int UserId, string CredentialVersion, long Expires);
public sealed class SupportConnections
{
    private readonly ConcurrentDictionary<string, SupportConnection> connections = new();
    public void Add(SupportConnection connection) => connections[connection.Id] = connection;
    public void Remove(string id) => connections.TryRemove(id, out _);
    public SupportConnection[] ForUser(int id) => connections.Values
        .Where(c => c.UserId == id)
        .ToArray();
    public SupportConnection[] All() => connections.Values.ToArray();
}

[Authorize]
public sealed class SupportHub(SupportConnections connections, AppDbContext db, JwtHelper jwt,
    SupportNotificationRecipients recipients, IConfiguration config) : Hub
{
    public override async Task OnConnectedAsync()
    {
        if (!config.GetValue<bool>("SupportRealtime:Enabled") || Context.User?.Identity?.IsAuthenticated != true ||
            Context.User?.FindAll(ClaimTypes.NameIdentifier).ToArray() is not { Length: 1 } ids ||
            !int.TryParse(ids[0].Value, out var id) || id <= 0 ||
            !long.TryParse(Context.User.FindFirstValue("exp"), out var exp) ||
            Context.User.FindFirstValue("credential_version") is not string version ||
            !await CurrentAsync(new(Context.ConnectionId, id, version, exp), db, jwt, Context.ConnectionAborted))
        {
            Context.Abort();
            return;
        }
        connections.Add(new(Context.ConnectionId, id, version, exp));
        await base.OnConnectedAsync();
    }
    public override Task OnDisconnectedAsync(Exception? exception)
    {
        connections.Remove(Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }

    // Acknowledgement only. No client-controlled user identity, role, conversation subscription or mutation.
    public async Task Acknowledge(string eventId)
    {
        if (eventId is not { Length: 32 }
            || !int.TryParse(Context.User?.FindFirstValue(ClaimTypes.NameIdentifier), out var user))
        {
            return;
        }
        var connection = connections.ForUser(user).SingleOrDefault(x => x.Id == Context.ConnectionId);
        if (connection is null || !await CurrentAsync(connection, db, jwt, Context.ConnectionAborted))
        {
            Context.Abort();
            return;
        }
        var row = await db.Set<Entities.SupportNotificationDelivery>().AsNoTracking().Where(d =>
            d.Outbox.EventId == eventId && d.RecipientUserId == user && d.Channel == "REALTIME")
            .Select(d => new
            {
                d.Id,
                d.MessageId
            }).SingleOrDefaultAsync(Context.ConnectionAborted);
        if (row is null || !await recipients.EligibleAsync(row.MessageId, user, Context.ConnectionAborted))
        {
            return;
        }
        await db.Set<Entities.SupportNotificationDelivery>()
            .Where(d => d.Id == row.Id &&
            (d.Status == "SENDING" || d.Status == "AWAITING_ACK" || d.Status == "PENDING"))
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, "SENT").SetProperty(d => d.LeaseOwner, (string?)null)
                .SetProperty(d => d.LeaseExpiresAt, (DateTime?)null), Context.ConnectionAborted);
    }
    public static async Task<bool> CurrentAsync(
        SupportConnection connection,
        AppDbContext db,
        JwtHelper jwt,
        CancellationToken token)
    {
        if (connection.Expires <= DateTimeOffset.UtcNow.ToUnixTimeSeconds())
        {
            return false;
        }
        var user = await db.Users
            .AsNoTracking()
            .Include(u => u.AuthProviders)
            .SingleOrDefaultAsync(u => u.Id == connection.UserId, token);
        return user?.Status == UserStatus.Active
            && jwt.HasCredential(user)
            && jwt.CredentialVersion(user) == connection.CredentialVersion;
    }
}
