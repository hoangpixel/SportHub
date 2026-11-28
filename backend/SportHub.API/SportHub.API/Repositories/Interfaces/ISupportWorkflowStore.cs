using SportHub.API.Entities;

namespace SportHub.API.Repositories.Interfaces;

// Queries are unexecuted sources; caller applies fresh authorization before enumeration.
// Write methods only stage state, require the current transaction and never SaveChanges.
public interface ISupportWorkflowStore
{
    IQueryable<Conversation> Conversations { get; }
    IQueryable<Message> PublicMessages { get; }
    IQueryable<SupportConversationEvent> Events { get; }
    IQueryable<SupportContactGrant> Grants { get; }
    Task<Conversation?> LockConversationAsync(int id, CancellationToken token = default);
    void StageConversation(Conversation conversation);
    void StageMessage(Message message);
    void StageGrant(SupportContactGrant grant);
    void StageEvent(SupportConversationEvent entry);
    void StageGrantRemoval(SupportContactGrant grant);
}
