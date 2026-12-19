namespace SportHub.API.Services.Interfaces;

// Identity only. Role/permission/scope decisions remain in the fresh Support policy.
public interface ISupportActorContext
{
    int RequireActorId();
    Task<int> RequireActiveActorIdAsync(CancellationToken token = default);
}
