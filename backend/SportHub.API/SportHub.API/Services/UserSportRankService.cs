using SportHub.API.DTOs.Rank;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services
{
    public class UserSportRankService : IUserSportRankService
    {
        private readonly IUserSportRankRepository  _repository;

        public UserSportRankService (
            IUserSportRankRepository repository
        ) {
            _repository = repository;
        }

        public async Task<UserSportRankDto?> GetByUserAndSportAsync(
            int userId,
            int sportId)
        {
            UserSportRank? rank = await _repository.GetByUserAndSportAsync(userId, sportId);
            return rank is null ? null : MapRankToDto(rank);
        }

        public async Task CreateUserSportRankAsync(
            int userId,
            int sportId)
        {
            UserSportRank rank = 
                new UserSportRank(userId, sportId);

            await _repository.AddAsync(rank);
            await _repository.SaveChangesAsync();
        }

        public async Task ApplyEloChangeAsync(
            int userId,
            int sportId,
            int delta)
        {
            var rank = await _repository.GetByUserAndSportAsync(
                userId, 
                sportId
            ) ?? throw new KeyNotFoundException(
                "User sport rank was not found.");

            rank.ApplyEloChange(delta);
            UpdateRankTier(rank);

            await _repository.SaveChangesAsync();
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
            rank.RankTier = rank.RatingPoints switch
            {
                < 100 => RankTier.IRON,
                < 200 => RankTier.BRONZE,
                < 300 => RankTier.SILVER,
                < 400 => RankTier.GOLD,
                < 500 => RankTier.PLATINUM,
                < 600 => RankTier.EMERALD,
                < 700 => RankTier.DIAMOND,
                < 800 => RankTier.MASTER,
                < 900 => RankTier.GRANDMASTER,
                _ => RankTier.CHALLENGER
            };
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