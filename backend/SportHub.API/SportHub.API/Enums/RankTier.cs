using System.Text.Json.Serialization;

namespace SportHub.API.Enums;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RankTier
{
    IRON,
    BRONZE,
    SILVER,
    GOLD,
    PLATINUM,
    EMERALD,
    DIAMOND,
    MASTER,
    GRANDMASTER,
    CHALLENGER
}