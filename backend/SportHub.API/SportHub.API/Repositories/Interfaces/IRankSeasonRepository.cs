using SportHub.API.Entities;
using SportHub.API.Enums;

namespace SportHub.API.Repositories.Interfaces;

public interface IRankSeasonRepository
{
    Task<RankSeason> CreateAsync(RankSeason season, CancellationToken cancellationToken = default);
    Task<RankSeason> TransitionAsync(int seasonId, RankSeasonStatus next, DateTime changedAt,
        CancellationToken cancellationToken = default);
}
