using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Repositories.Interfaces;

namespace SportHub.API.Repositories;

public sealed class SupportWorkflowStore(AppDbContext db) : ISupportWorkflowStore
{
    public IQueryable<Conversation> Conversations => db.Conversations.AsNoTracking();
    public IQueryable<Message> PublicMessages => db.Messages.AsNoTracking().Where(m => !m.IsDeleted);
    public IQueryable<SupportConversationEvent> Events => db.Set<SupportConversationEvent>().AsNoTracking();
    public IQueryable<SupportContactGrant> Grants => db.Set<SupportContactGrant>().AsNoTracking();

    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Support writes require the current transaction.");
        }
    }

    public async Task<Conversation?> LockConversationAsync(int id, CancellationToken token = default)
    {
        if (id <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(id));
        }
        RequireTransaction();
        if (db.ChangeTracker.Entries<Conversation>().Any(e => e.Entity.Id == id))
        {
            throw new InvalidOperationException("Lock before tracking the Support conversation.");
        }        // Materialize directly, without an outer query wrapping FOR UPDATE.
        var rows = await db.Conversations
            .FromSqlInterpolated($"SELECT * FROM `Conversations` WHERE `Id`={id} FOR UPDATE")
            .ToListAsync(token);
        return rows.SingleOrDefault();
    }

    private void Stage<T>(T entity) where T : class
    {
        ArgumentNullException.ThrowIfNull(entity);
        RequireTransaction();
        if (db.Entry(entity).State != EntityState.Detached)
        {
            throw new InvalidOperationException("Only new detached Support records can be staged.");
        }        // Do not recursively attach account/role graphs through navigations.
        db.Entry(entity).State = EntityState.Added;
    }
    public void StageConversation(Conversation conversation) => Stage(conversation);
    public void StageMessage(Message message)
    {
        Stage(message);
        // Same graph, DbContext, SaveChanges and transaction as the message; never publish here.
        var conversation = message.Conversation ?? throw new InvalidOperationException("Support aggregate required.");
        Stage(new SupportNotificationOutbox
        {
            Message = message,
            Conversation = conversation,
            CreatedAt = message.SentAt
        });
    }
    public void StageGrant(SupportContactGrant grant) => Stage(grant);
    public void StageEvent(SupportConversationEvent entry) => Stage(entry);
    public void StageGrantRemoval(SupportContactGrant grant)
    {
        ArgumentNullException.ThrowIfNull(grant);
        if (grant.Id <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(grant));
        }
        RequireTransaction();
        db.Entry(grant).State = EntityState.Deleted;
    }
}
