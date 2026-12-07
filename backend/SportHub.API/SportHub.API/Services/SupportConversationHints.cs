using Microsoft.AspNetCore.SignalR;
using SportHub.API.Data;
using SportHub.API.Helpers;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

// Notify connected clients after commit, independently of the outbox worker.
public sealed class SupportConversationHints(AppDbContext db, SupportConnections connections,
    IHubContext<SupportHub> hub, ISupportAccessPolicy policy, SupportNotificationRecipients recipients,
    JwtHelper jwt, IConfiguration config,
    ILogger<SupportConversationHints> logger)
{
    public async Task ChangedAsync(
        int conversationId,
        long version,
        int? messageId = null,
        int? previousAssigneeId = null)
    {
        if (!config.GetValue<bool>("SupportRealtime:Enabled"))
        {
            return;
        }
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            foreach (var user in connections.All().GroupBy(connection => connection.UserId))
            {
                var canView = await policy.CanViewConversationAsync(user.Key, conversationId, timeout.Token);
                if (!canView && user.Key != previousAssigneeId)
                {
                    continue;
                }
                var targets = new List<string>();
                foreach (var connection in user)
                {
                    if (await SupportHub.CurrentAsync(connection, db, jwt, timeout.Token))
                    {
                        targets.Add(connection.Id);
                    }
                    else
                    {
                        connections.Remove(connection.Id);
                    }
                }
                if (targets.Count == 0)
                {
                    continue;
                }
                var clients = hub.Clients.Clients(targets);
                if (!canView)
                {
                    await clients.SendAsync("SupportInboxChanged", timeout.Token);
                    continue;
                }
                var unreadMessageId = messageId is int id
                    && await recipients.EligibleAsync(
                    id,
                    user.Key,
                    timeout.Token) ? messageId : null;
                await clients.SendAsync("SupportConversationChanged", new
                {
                    conversationId,
                    version,
                    messageId = unreadMessageId
                }, timeout.Token);
            }
        }
        catch
        {
            logger.LogWarning("Support lifecycle hint unconfirmed; classification=HINT_FAILED. Reconnect resynchronizes through REST.");
        }
    }
}
