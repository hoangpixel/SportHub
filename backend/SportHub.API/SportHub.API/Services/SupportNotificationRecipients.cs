using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

public sealed class SupportNotificationRecipients(AppDbContext db, ISupportAccessPolicy policy)
{
    public async Task<bool> EligibleAsync(int messageId, int recipient, CancellationToken token)
    {
        var message = await db.Messages.AsNoTracking().Where(m => m.Id == messageId && !m.IsDeleted)
            .Select(m => new
            {
                m.SenderId,
                m.ConversationId,
                m.Conversation!.CustomerId
            }).SingleOrDefaultAsync(token);
        if (message is null || recipient == message.SenderId || !await db.Users.AsNoTracking()
            .AnyAsync(u => u.Id == recipient && u.Status == UserStatus.Active, token))
        {
            return false;
        }
        if (message.SenderId != message.CustomerId && recipient != message.CustomerId)
        {
            return false;
        }
        if (message.SenderId == message.CustomerId && !await policy.IsOperatorAsync(recipient, token))
        {
            return false;
        }
        return await policy.CanViewConversationAsync(recipient, message.ConversationId, token);
    }

    public async Task<int[]> ResolveAsync(int messageId, CancellationToken token)
    {
        var message = await db.Messages.AsNoTracking().Where(m => m.Id == messageId && !m.IsDeleted)
            .Select(m => new
            {
                m.SenderId,
                m.Conversation!.CustomerId
            }).SingleOrDefaultAsync(token);
        if (message is null)
        {
            return [];
        }
        if (message.SenderId != message.CustomerId)
        {
            return await EligibleAsync(messageId, message.CustomerId, token) ? [message.CustomerId] : [];
        }        // Bounded keyset batches. Every candidate still passes current Policy B, never role-only broadcast.
        var result = new List<int>();
        var after = 0;
        while (true)
        {
            var candidates = await db.Users
                .AsNoTracking()
                .Where(u => u.Id > after && u.Status == UserStatus.Active &&
                u.UserRoles.Any(r => r.Role.Name == "ADMIN" || r.Role.Name == "STAFF" || r.Role.Name == "OWNER"))
                .OrderBy(u => u.Id)
                .Select(u => u.Id)
                .Take(100)
                .ToArrayAsync(token);
            if (candidates.Length == 0)
            {
                break;
            }
            foreach (var id in candidates)
            {
                if (await EligibleAsync(messageId, id, token))
                {
                    result.Add(id);
                }
            }
            after = candidates[^1];
        }
        return result.ToArray();
    }
}
