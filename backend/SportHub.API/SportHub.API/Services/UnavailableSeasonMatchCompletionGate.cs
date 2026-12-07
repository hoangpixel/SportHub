using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

// Deliberately has no configuration switch, environment bypass or always-ready fallback.
public sealed class UnavailableSeasonMatchCompletionGate : ISeasonMatchCompletionGate
{
    public Task<bool> IsCompleteAsync(
        SeasonMatchCompletionRequest season,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(false);
    }
}
