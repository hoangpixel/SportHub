namespace SportHub.API.Services.Interfaces;

public sealed record SeasonMatchCompletionRequest(
    int SeasonId, int SportId, DateTime StartAt, DateTime EndAt, int Version);

/// <summary>
/// Called while the Sport and Season locks are held. Phase 3 must verify committed
/// match/result provenance and coordinate every ranked writer with the same Sport lock.
/// Return promptly; never wait here for outstanding matches to finish.
/// </summary>
public interface ISeasonMatchCompletionGate
{
    Task<bool> IsCompleteAsync(
        SeasonMatchCompletionRequest season,
        CancellationToken cancellationToken = default);
}
