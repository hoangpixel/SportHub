using SportHub.API.Data;
using SportHub.API.Domain.Ranking;
using SportHub.API.Exceptions;
using SportHub.API.Repositories;

namespace SportHub.API.Services;

internal static class SeasonActivationEvidence
{
    public static async Task RequireNoUnboundConflictAsync(
        AppDbContext context,
        int sport,
        CancellationToken token)
    {
        var store = new MatchIntegrationRepository(context);
        var ids = new List<int>();
        await using (var q = store.Command("SELECT m.id FROM matches m JOIN tournaments t ON t.id=m.tournament_id WHERE t.sport_id=@sport AND t.is_ranked=1 AND m.rank_season_id IS NULL ORDER BY m.id", ("@sport", sport)))
        await using (var r = await q.ExecuteReaderAsync(token))
            while (await r.ReadAsync(token))
            {
                ids.Add(r.GetInt32(0));
            }
        var validator = new RankedMatchService(
            context,
            store,
            new TeamEloPolicyV1(new EloRatingService()),
            TimeProvider.System);
        foreach (var id in ids)
        {
            var m = (await store.FindAsync(id, false, token))!;
            var history = await store.HistoryAsync(id, token);
            if (!EmptySeasonVoidEvidence.HasActivity(m, history.Count))
            {
                continue;
            }
            if (m.Kind != "WALKOVER"
                || !await validator.EvidenceValidAsync(
                m,
                history,
                true,
                token)
                || (await store.RosterAsync(
                m,
                token,
                false)).Count == 0)
            {
                throw new ConflictException("Unbound legacy Match evidence requires a reviewed reconciliation.");
            }
        }
    }
}
