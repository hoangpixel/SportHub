using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

public sealed class UnapprovedRankedMatchRatingPolicy : IRankedMatchRatingPolicy
{
    public string? PolicyId => null;
    public Task<IReadOnlyDictionary<int, int>?> CalculateAsync(
        MatchRatingInput input,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyDictionary<int, int>?>(null);
    }
}
