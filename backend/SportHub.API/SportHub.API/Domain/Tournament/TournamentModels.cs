namespace SportHub.API.Domain.Tournament;

public enum FourTeamMode { RoundRobin, Knockout }
public enum TwelveTeamMode { ThreeGroups, FourGroups }
public enum TieBreakerMode { H2hFirst, GdFirst }
public enum MatchStage { Group, Knockout }

public sealed record Team(int Id, int Seed, int? DrawLot = null);
public sealed record TournamentOptions(
    FourTeamMode FourTeams = FourTeamMode.RoundRobin,
    TwelveTeamMode TwelveTeams = TwelveTeamMode.ThreeGroups,
    bool HasFinal = false,
    bool HasThirdPlace = false,
    TieBreakerMode TieBreaker = TieBreakerMode.H2hFirst);

public sealed record Cards(int Yellow = 0, int IndirectRed = 0, int DirectRed = 0)
{
    public int FairPlay => -Yellow - 3 * IndirectRed - 4 * DirectRed;
    internal bool IsValid => Yellow >= 0 && IndirectRed >= 0 && DirectRed >= 0;
}

public sealed record MatchScore(
    int Home,
    int Away,
    int? PenaltiesHome = null,
    int? PenaltiesAway = null,
    Cards? HomeCards = null,
    Cards? AwayCards = null,
    int HomeSportsmanshipPenalty = 0,
    int AwaySportsmanshipPenalty = 0);

public sealed record Match(
    int Id,
    MatchStage Stage,
    int Round,
    int HomeTeamId,
    int AwayTeamId,
    string? Group = null);
public sealed record TournamentGroup(string Name, IReadOnlyList<Team> Teams, IReadOnlyList<Match> Matches);
public sealed record GroupStanding(Team Team, int Played, int Wins, int Draws, int Losses, int GoalsFor,
    int GoalsAgainst, int FairPlay)
{
    public int Points => 3 * Wins + Draws;
    public int GoalDifference => GoalsFor - GoalsAgainst;
}

public abstract record BracketSlot
{
    public sealed record Entrant(int TeamId) : BracketSlot;
    public sealed record Winner(int MatchId) : BracketSlot;
    public sealed record Loser(int MatchId) : BracketSlot;
}

public sealed record BracketNode(
    int Id,
    int Round,
    BracketSlot Home,
    BracketSlot Away,
    bool IsThirdPlace = false);
public sealed record TournamentPlan(IReadOnlyList<TournamentGroup> Groups, IReadOnlyList<BracketNode> Bracket,
    TournamentOptions Options);
public sealed record KnockoutResult(int WinnerTeamId, int LoserTeamId);
