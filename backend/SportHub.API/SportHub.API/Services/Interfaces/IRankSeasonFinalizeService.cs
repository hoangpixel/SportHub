using SportHub.API.DTOs.Rank;

namespace SportHub.API.Services.Interfaces;

public interface IRankSeasonFinalizeService
{
    Task<SeasonFinalizeResult> FinalizeAsync(int seasonId, CancellationToken cancellationToken = default);
}
