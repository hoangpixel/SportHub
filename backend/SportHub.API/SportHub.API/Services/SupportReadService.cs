using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.DTOs;
using SportHub.API.DTOs.Common;
using SportHub.API.DTOs.Support;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

// Fresh policy queries for each statement and response-boundary checks, not a revocation lock.
// Count/page/rechecks can observe different read views. No query or actor capability is cached.
public sealed class SupportReadService(
    AppDbContext db,
    ISupportActorContext actors,
    ISupportAccessPolicy policy) : ISupportReadService
{
    private IQueryable<Conversation> Source => db.Conversations.AsNoTracking();
    private async Task<int> Actor(CancellationToken token) => await actors.RequireActiveActorIdAsync(token);
    private async Task Recheck(int actor, CancellationToken token)
    {
        if (await Actor(token) != actor)
        {
            throw new SupportAuthenticationRequiredException();
        }
    }
    private async Task<IQueryable<Conversation>> Inbox(int actor, CancellationToken token)
    {
        await Recheck(actor, token);
        await policy.RequireOperatorAsync(actor, token);
        return await policy.ApplyVisibleToAsync(Source, actor, token);
    }
    private async Task<IQueryable<Conversation>> Visible(int actor, CancellationToken token)
    {
        await Recheck(actor, token);
        var operators = await policy.ApplyVisibleToAsync(Source, actor, token);
        return Source.Where(c => c.CustomerId == actor || operators.Any(v => v.Id == c.Id));
    }
    private async Task CheckRows(int actor, IEnumerable<int> ids, bool inbox, CancellationToken token)
    {
        var keys = ids.Distinct().ToArray();
        var visible = inbox ? await Inbox(actor, token) : await Visible(actor, token);
        if (keys.Length > 0 && await visible.CountAsync(c => keys.Contains(c.Id), token) != keys.Length)
        {
            throw new SupportAccessDeniedException(); // Reject the entire response; never filter a page in memory.
        }
    }
    private async Task RequireParent(int actor, int id, CancellationToken token)
    {
        if (id <= 0)
        {
            throw new ArgumentException("Invalid Support id.");
        }
        if (!await Source.AnyAsync(c => c.Id == id, token))
        {
            throw new KeyNotFoundException();
        }
        if (!await (await Visible(actor, token)).AnyAsync(c => c.Id == id, token))
        {
            throw new SupportAccessDeniedException();
        }
    }
    public async Task<SupportReadPage<SupportConversationResponse>> MyAsync(
        int page,
        int size,
        CancellationToken token = default)
    {
        var offset = SupportReadQueries.Offset(page, size);
        var actor = await Actor(token);
        var total = await Source.CountAsync(c => c.CustomerId == actor, token);
        await Recheck(actor, token);
        var items = await SupportReadQueries.Conversations(SupportReadQueries.Ordered(Source.Where(c => c.CustomerId == actor))
            .Skip(offset)
            .Take(size)).ToListAsync(token);
        await Recheck(actor, token);
        if (await Source.CountAsync(c => items.Select(i => i.Id).Contains(c.Id)
            && c.CustomerId == actor, token) != items.Count)
        {
            throw new SupportAccessDeniedException();
        }
        return new(items, page, size, total);
    }
    public async Task<SupportReadPage<SupportConversationResponse>> InboxAsync(
        string? status,
        int page,
        int size,
        CancellationToken token = default)
    {
        var offset = SupportReadQueries.Offset(page, size);
        var actor = await Actor(token);
        var total = await SupportReadQueries.Status(await Inbox(actor, token), status).CountAsync(token);
        var items = await SupportReadQueries.Conversations(SupportReadQueries.Ordered(SupportReadQueries.Status(await Inbox(actor, token), status))
            .Skip(offset)
            .Take(size)).ToListAsync(token);
        await CheckRows(actor, items.Select(c => c.Id), true, token);
        return new(items, page, size, total);
    }
    public async Task<SupportConversationResponse> DetailAsync(int id, CancellationToken token = default)
    {
        var actor = await Actor(token);
        await RequireParent(actor, id, token);
        var result = await SupportReadQueries.Conversations((await Visible(actor, token)).Where(c => c.Id == id)).SingleOrDefaultAsync(token)
            ?? throw new SupportAccessDeniedException();
        await CheckRows(actor, [id], false, token);
        return result;
    }
    public async Task<SupportReadPage<SupportUserSummary>> CustomersAsync(
        string? keyword,
        int page,
        int size,
        CancellationToken token = default)
    {
        var offset = SupportReadQueries.Offset(page, size);
        var actor = await Actor(token);
        async Task<IQueryable<User>> Query()
        {
            await Recheck(actor, token);
            return SupportReadQueries.Keyword(await policy.ApplyContactableCustomersAsync(
                db.Users.AsNoTracking(),
                actor,
                token), keyword);
        }
        var total = await (await Query()).CountAsync(token);
        // Stable username order, unique Id tie-breaker (J2EE search did not specify a sort).
        var items = await SupportReadQueries.Users((await Query())
            .OrderBy(u => u.Username)
            .ThenBy(u => u.Id)
            .Skip(offset)
            .Take(size)).ToListAsync(token);
        var keys = items.Select(u => u.Id).ToArray();
        var final = await Query();
        if (keys.Length > 0 && await final.CountAsync(u => keys.Contains(u.Id), token) != keys.Length)
        {
            throw new SupportAccessDeniedException();
        }
        return new(items, page, size, total);
    }
    public async Task<SupportReadPage<SupportMessageResponse>> MessagesAsync(
        int id,
        int page,
        int size,
        CancellationToken token = default)
    {
        var offset = SupportReadQueries.Offset(page, size);
        var actor = await Actor(token);
        await RequireParent(actor, id, token);
        async Task<IQueryable<Message>> Query()
        {
            var parent = (await Visible(actor, token)).Where(c => c.Id == id);
            return db.Messages
                .AsNoTracking()
                .Where(m => m.ConversationId == id
                    && !m.IsDeleted
                    && parent.Any(c => c.Id == m.ConversationId));
        }
        var total = await (await Query()).CountAsync(token);
        var items = await SupportReadQueries.Messages((await Query())
            .OrderByDescending(m => m.SentAt)
            .ThenByDescending(m => m.Id)
            .Skip(offset)
            .Take(size)).ToListAsync(token);
        await RequireParent(actor, id, token);
        return new(items, page, size, total);
    }
    public async Task<List<ConversationDto>> LegacyMyAsync(CancellationToken token = default)
    {
        var actor = await Actor(token);
        var items = await Source
            .Where(c => c.CustomerId == actor)
            .OrderByDescending(c => c.LastMessageAt)
            .ThenByDescending(c => c.Id)
            .Select(c => new ConversationDto
            {
                Id = c.Id,
                Status = c.Status,
                AssignedStaffId = c.AssignedStaffId,
                CreatedAt = c.CreatedAt,
                UpdatedAt = c.UpdatedAt
            })
            .ToListAsync(token);
        await Recheck(actor, token);
        var keys = items.Select(c => c.Id).ToArray();
        if (keys.Length > 0
            && await Source.CountAsync(c => keys.Contains(c.Id)
            && c.CustomerId == actor, token) != keys.Length)
        {
            throw new SupportAccessDeniedException();
        }
        return items;
    }
    public async Task<List<ConversationDto>> LegacyInboxAsync(
        bool assigned,
        CancellationToken token = default)
    {
        var actor = await Actor(token);
        var query = await Inbox(actor, token);
        query = assigned ? query.Where(c => c.AssignedStaffId == actor) : query.Where(c => c.AssignedStaffId == null);
        var items = await SupportReadQueries.Ordered(query).Select(c => new ConversationDto
        {
            Id = c.Id,
            CustomerId = c.CustomerId,
            CustomerName = c.Customer!.Username,
            AssignedStaffId = c.AssignedStaffId,
            AssignedStaffName = c.AssignedStaff == null ? null : c.AssignedStaff.Username,
            Status = c.Status,
            CreatedAt = c.CreatedAt,
            UpdatedAt = c.UpdatedAt
        }).ToListAsync(token);
        await CheckRows(actor, items.Select(c => c.Id), true, token);
        return items;
    }
    public async Task<PagedResponse<MessageDto>> LegacyMessagesAsync(
        int id,
        int page,
        int pageSize,
        CancellationToken token = default)
    {
        if (page < 1 || pageSize < 1)
        {
            throw new ArgumentException("Invalid Support pagination.");
        }
        var result = await MessagesAsync(id, page - 1, Math.Min(pageSize, 100), token);
        return new()
        {
            Page = page,
            Size = result.Size,
            TotalItems = result.TotalElements,
            TotalPages = result.TotalPages,
            Items = result.Content.Reverse().Select(m => new MessageDto
            {
                Id = m.Id,
                ConversationId = m.ConversationId,
                SenderId = m.Sender.Id,
                SenderName = m.Sender.Username,
                Content = m.Content,
                SentAt = m.SentAt,
                IsDeleted = false
            }).ToList()
        };
    }
}
