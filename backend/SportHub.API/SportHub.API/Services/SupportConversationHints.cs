using Microsoft.AspNetCore.SignalR;
using SportHub.API.Data;
using SportHub.API.Helpers;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

// Non-message lifecycle changes use a best-effort GET invalidation hint after confirmed commit.
// These hints carry no private data and are not durable message/email delivery records.
public sealed class SupportConversationHints(AppDbContext db, SupportConnections connections,
    IHubContext<SupportHub> hub, ISupportAccessPolicy policy, JwtHelper jwt, IConfiguration config,
    ILogger<SupportConversationHints> logger)
{
    public async Task ChangedAsync(int conversationId, long version)
    {
        if (!config.GetValue<bool>("SupportRealtime:Enabled")) return;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            foreach (var connection in connections.All())
            {
                if (!await SupportHub.CurrentAsync(connection, db, jwt, timeout.Token)) { connections.Remove(connection.Id); continue; }
                if (!await policy.CanViewConversationAsync(connection.UserId, conversationId, timeout.Token)) continue;
                await hub.Clients.Client(connection.Id).SendAsync("SupportConversationChanged", new { conversationId, version }, timeout.Token);
            }
        }
        catch { logger.LogWarning("Support lifecycle hint unconfirmed; classification=HINT_FAILED. Reconnect resynchronizes through REST."); }
    }
}
