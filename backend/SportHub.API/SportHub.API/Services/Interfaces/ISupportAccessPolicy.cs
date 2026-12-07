using SportHub.API.Entities;

namespace SportHub.API.Services.Interfaces;

// IDs must come from the authenticated server-side actor/resource. Policy reloads persisted
// state; callers cannot supply roles, permission lists or conversation scope assertions.
public interface ISupportAccessPolicy
{
    Task<bool> HasRoleAsync(int actorId, string role, CancellationToken token = default);
    Task<bool> HasPermissionAsync(int actorId, string permission, CancellationToken token = default);
    Task<bool> IsAdminAsync(int actorId, CancellationToken token = default);
    Task<bool> IsOperatorAsync(int actorId, CancellationToken token = default);
    Task<bool> CanViewGeneralAsync(int actorId, CancellationToken token = default);
    Task<bool> CanReplyGeneralAsync(int actorId, CancellationToken token = default);
    Task<bool> CanViewScopedAsync(int actorId, CancellationToken token = default);
    Task<bool> CanViewConversationAsync(int actorId, int conversationId, CancellationToken token = default);
    // Operator reply capability only. Customer own-thread reply/status rules belong to N3.3.
    Task<bool> CanReplyConversationAsync(int actorId, int conversationId, CancellationToken token = default);
    Task<bool> CanManageConversationAsync(int actorId, int conversationId, CancellationToken token = default);
    Task<bool> CanContactCustomerAsync(int actorId, int customerId, CancellationToken token = default);
    Task<IReadOnlyList<int>?> ReadEmploymentContactVenuesAsync(
        int actorId,
        int customerId,
        CancellationToken token = default);
    Task RequireOperatorAsync(int actorId, CancellationToken token = default);
    Task RequireContactAsync(int actorId, int customerId, CancellationToken token = default);
    // Requires current operator capability. Filters ACTIVE USER candidates before count/page;
    // contact capability is independent of conversation visibility. Execute promptly: actor
    // capabilities are read at construction, grant/ownership/eligibility at execution's read view.
    Task<IQueryable<User>> ApplyContactableCustomersAsync(
        IQueryable<User> source,
        int actorId,
        CancellationToken token = default);
    // Operator inbox filter; caller MUST apply before Count/Skip/Take. Does not enumerate source.
    Task<IQueryable<Conversation>> ApplyVisibleToAsync(
        IQueryable<Conversation> source,
        int actorId,
        CancellationToken token = default);
}
