using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace SportHub.API.Domain.Ranking;

public static class TournamentRosterIntegrity
{
    public static string Hash(IEnumerable<(int UserId, int Rating, string Tier)> source) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(";", source
            .OrderBy(p => p.UserId)
            .Select(p => string.Join(
                ":",
                p.UserId.ToString(CultureInfo.InvariantCulture),
                p.Rating.ToString(CultureInfo.InvariantCulture),
                p.Tier))))));
}
