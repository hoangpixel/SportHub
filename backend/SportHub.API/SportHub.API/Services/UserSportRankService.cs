using SportHub.API.DTOs.Rank;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services
{
    public class UserSportRankService : IUserSportRankService
    {
        private readonly IUserSportRankRepository _repository;

        public UserSportRankService(
            IUserSportRankRepository repository
        )
        {
            _repository = repository;
        }

        public async Task<UserSportRankDto?> GetByUserAndSportAsync(
            int userId,
            int sportId)
        {
            UserSportRank? rank = await _repository.GetByUserAndSportAsync(userId, sportId);
            return rank is null ? null : MapRankToDto(rank);
        }

        public async Task<bool> CreateUserSportRankAsync(
            int userId,
            int sportId)
        {
            var created = false;
            await _repository.WithSeasonBarrierAsync(sportId, false, async () =>
            {
                if (await _repository.GetByUserAndSportAsync(userId, sportId) is { } existing)
                {
                    await _repository.ValidateCurrentEnrollmentAsync(existing);
                    return;
                }
                UserSportRank rank =
                    new UserSportRank(userId, sportId);

                await _repository.AddAsync(rank);
                await _repository.SaveChangesAsync();
                created = true;
            });
            return created;
        }

        public async Task ApplyEloChangeAsync(
            int userId,
            int sportId,
            int delta)
        {
            await _repository.WithSeasonBarrierAsync(sportId, true, async () =>
            {
                var rank = await _repository.GetByUserAndSportAsync(
                    userId,
                    sportId
                ) ?? throw new KeyNotFoundException(
                    "User sport rank was not found.");

                rank.ApplyEloChange(delta);
                UpdateRankTier(rank);

                await _repository.SaveChangesAsync();
            });
        }

        public async Task<List<UserSportRankDto>> GetByUserIdAsync(
            int userId)
        {
            List<UserSportRank> ranks =
                await _repository.GetByUserIdAsync(userId);

            return ranks.Select(MapRankToDto).ToList();
        }

        public async Task<List<UserSportRankDto>> GetBySportIdAsync(
            int sportId)
        {
            List<UserSportRank> ranks =
                await _repository.GetBySportIdAsync(sportId);

            return ranks.Select(MapRankToDto).ToList();
        }

        private static void UpdateRankTier(UserSportRank rank)
        {
            rank.RankTier = Domain.Ranking.RankTierCalculator.Calculate(rank.RatingPoints);
        }

        private static UserSportRankDto MapRankToDto(UserSportRank rank)
        {
            return new UserSportRankDto(
                rank.Id,
                rank.UserId,
                rank.SportId,
                rank.RatingPoints,
                rank.RankTier,
                rank.RankedMatches,
                rank.Wins,
                rank.Losses,
                rank.Draws,
                rank.UpdatedAt
            );
        }
    }
}
