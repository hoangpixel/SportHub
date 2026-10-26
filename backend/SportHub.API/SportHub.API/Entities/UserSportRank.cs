using SportHub.API.Enums;
namespace SportHub.API.Entities
{
    public class UserSportRank
    {
        public int Id { get; set; }
        public int UserId { get; set; }
        public int SportId { get; set; }
        public int RatingPoints { get; set; } = 0;
        public RankTier RankTier { get; set; }
            = RankTier.IRON;
        public int RankedMatches { get; set; } = 0;
        public int Wins { get; set; } = 0;
        public int Losses { get; set; } = 0;
        public int Draws { get; set; } = 0;
        public DateTime UpdatedAt { get; set; } 
            = DateTime.UtcNow;
        public DateTime CreatedAt { get; set; } 
            = DateTime.UtcNow;

        public User? User { get; set; } = null;
        public Sport? Sport { get; set; } = null;

        public UserSportRank(int userId, int sportId)
        {
            UserId = userId;
            SportId = sportId;
        }
        public void ApplyEloChange(int delta)
        {
            RatingPoints += delta;
        }
    }
}