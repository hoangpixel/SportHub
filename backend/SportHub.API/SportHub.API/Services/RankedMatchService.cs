using SportHub.API.Domain.Tournament;
using System.Data;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Domain.Ranking;
using SportHub.API.DTOs.Rank;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Repositories;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

public sealed class RankedMatchService(AppDbContext context, MatchIntegrationRepository store,
    IRankedMatchRatingPolicy ratingPolicy, TimeProvider clock)
{
    public const string AdministrativePolicy = "ADMIN_NO_RATING_V1";

    // Narrow read contract for the existing Start UI; it grants no mutation eligibility.
    public async Task<object> ReadStartRosterAsync(int id, int actor, CancellationToken token = default)
    {
        await using var read = await ReadOnlyInspectionTransaction.BeginAsync(context, token);
        if (!await SeasonFinalizationAuthorization.HasAsync(context, actor, Permissions.ManageMatches, token))
        {
            throw new SeasonAdminForbiddenException();
        }
        var match = await store.FindAsync(id, false, token) ?? throw new KeyNotFoundException("Match not found.");
        if (!await ContractVenueScope.CanOperateMatch(context, actor, id, UtcNow(), token))
        {
            throw new SeasonAdminForbiddenException();
        }
        var roster = await store.RosterAsync(match, token, lockEligibility: false);
        var selected = await store.HistoryAsync(id, token);
        var playerIds = roster.Select(player => player.UserId).Distinct().ToArray();
        var identities = await context.Users.AsNoTracking().Where(user => playerIds.Contains(user.Id))
            .Select(user => new
            {
                user.Id,
                user.Username,
                FullName = user.Profile == null ? null : user.Profile.FullName
            })
            .ToDictionaryAsync(user => user.Id, token);
        var players = roster.Select(player =>
        {
            identities.TryGetValue(player.UserId, out var identity);
            var displayName = !string.IsNullOrWhiteSpace(player.DisplayName) ? player.DisplayName :
                !string.IsNullOrWhiteSpace(identity?.FullName) ? identity.FullName.Trim() :
                !string.IsNullOrWhiteSpace(identity?.Username) ? identity.Username.Trim() : "Cầu thủ";
            return new
            {
                player.UserId,
                player.TournamentTeamId,
                player.Eligible,
                DisplayName = displayName
            };
        }).ToArray();
        var sportsmanship = await context.MatchSportsmanshipConfirmations.AsNoTracking()
            .SingleOrDefaultAsync(row => row.MatchId == id, token);
        return new
        {
            MatchId = match.Id,
            match.TournamentId,
            match.Status,
            match.TournamentStatus,
            match.Ranked,
            match.BracketType,
            match.GroupName,
            match.UsesTournamentEngine,
            Team1Id = match.Team1,
            Team2Id = match.Team2,
            match.Kind,
            match.Outcome,
            match.Score1,
            match.Score2,
            match.Winner,
            SportsmanshipTeam1Penalty = sportsmanship?.Team1Penalty,
            SportsmanshipTeam2Penalty = sportsmanship?.Team2Penalty,
            SportsmanshipConfirmedAt = sportsmanship?.ConfirmedAt,
            SelectedUserIds = selected.Select(p => p.UserId).ToArray(),
            Players = players
        };
    }

    public Task<MatchIntegrationResult> StartAsync(
        int id,
        IReadOnlyCollection<int> users,
        int actor,
        CancellationToken token = default) =>
        RunAsync(
            id,
            actor,
            true,
            async (m, season) =>
        {
            if (m.Status != "SCHEDULED"
                || m.StartedAt is not null
                || m.SeasonId is not null
                || m.TournamentStatus != "ONGOING"
                || m.BracketType is not ("SINGLE_ELIMINATION" or "ROUND_ROBIN"))
            {
                return Fail("MatchNotStartable");
            }
            if (!await context.Sports.AnyAsync(sport => sport.Id == m.SportId && sport.Status == "ACTIVE", token))
            {
                return Fail("SportInactive");
            }
            if (m.Team1 is null || m.Team2 is null || m.Team1 == m.Team2)
            {
                return Fail("InvalidTeams");
            }
            var now = UtcNow();
            if (m.Ranked
                && (season is null
                || season.Status != RankSeasonStatus.ACTIVE
                || season.EnrollmentActivatedAt is null
                || now < season.StartAt
                || now >= season.EndAt))
            {
                return Fail("ActiveSeasonRequired");
            }
            var roster = await store.RosterAsync(m, token, lockEligibility: true);
            var selected = roster.Where(p => users.Contains(p.UserId)).ToArray();
            if (users.Count == 0
                || users.Count != users
                .Distinct()
                .Count()
                || selected.Length != users.Count
                || selected.Any(p => !p.Eligible)
                ||
                !selected.Any(p => p.TournamentTeamId == m.Team1)
                || !selected.Any(p => p.TournamentTeamId == m.Team2))
            {
                return Fail("InvalidRoster");
            }
            if ((await store.HistoryAsync(id, token)).Count != 0)
            {
                return Fail("HistoryConflict");
            }
            if (m.Ranked && season is not null)
            {
                var ranks = await context.UserSportRanks.AsNoTracking()
                    .Where(r => r.SportId == m.SportId && users.Contains(r.UserId))
                    .ToListAsync(token);
                foreach (var rank in ranks)
                {
                    var enrollment = await context.UserSeasonEnrollments
                        .AsNoTracking()
                        .SingleOrDefaultAsync(e => e.SeasonId == season.Id
                            && e.UserId == rank.UserId, token);
                    if (enrollment is null || !enrollment.Matches(season, rank) || enrollment.EnrolledAt > now)
                    {
                        return Fail("ValidEnrollmentRequired");
                    }
                }

                // RunAsync holds the Sport and Season locks and commits these rows with the match start.
                var newRanks = users.Except(ranks.Select(rank => rank.UserId)).Order()
                    .Select(userId => new UserSportRank(userId, m.SportId)
                    {
                        CreatedAt = now,
                        UpdatedAt = now
                    })
                    .ToArray();
                if (newRanks.Length > 0)
                {
                    context.UserSportRanks.AddRange(newRanks);
                    await context.SaveChangesAsync(token);
                    context.UserSeasonEnrollments.AddRange(newRanks.Select(rank =>
                        new UserSeasonEnrollment(
                            season.Id,
                            season.Version,
                            rank,
                            SeasonEnrollmentSource.NEW_RANK,
                            now)));
                    await context.SaveChangesAsync(token);
                }
            }
            foreach (var p in selected.OrderBy(p => p.UserId))
            {
                await store.ExecuteAsync(
                    "INSERT INTO match_participants(match_id,user_id,tournament_team_id,result,rating_change,created_at) VALUES(@m,@u,@t,'PENDING',0,@now)",
                    ("@m", id),
                    ("@u", p.UserId),
                    ("@t", p.TournamentTeamId),
                    ("@now", now));
            }
            await store.ExecuteAsync(
                """
                UPDATE matches SET status='IN_PROGRESS',actual_start_at=@now,rank_season_id=@season,
                rank_season_version=@version,start_roster_count=@count,started_by=@actor,updated_at=@now
                WHERE id=@id AND status='SCHEDULED' AND actual_start_at IS NULL
                """,
                ("@now", now),
                ("@season", season?.Id),
                ("@version", season?.Version),
                ("@count", users.Count),
                ("@actor", actor),
                ("@id", id));
            return new(true, "Started", season?.Id);
        },
            token);

    public Task<MatchIntegrationResult> ConfirmSportsmanshipAsync(
        int id,
        int team1Penalty,
        int team2Penalty,
        int actor,
        CancellationToken token = default) => RunAsync(id, actor, false, async (match, _) =>
    {
        var isGroup = match.GroupName is not null || match.BracketType == "ROUND_ROBIN";
        if (!isGroup)
        {
            return Fail("SportsmanshipRequiresGroupMatch");
        }
        if (match.Status != "IN_PROGRESS" || match.TournamentStatus is not ("ONGOING" or "PAUSED"))
        {
            return Fail("SportsmanshipRequiresInProgressMatch");
        }
        if (team1Penalty < 0 || team2Penalty < 0)
        {
            return Fail("InvalidSportsmanshipPenalty");
        }
        var existing = await context.MatchSportsmanshipConfirmations
            .SingleOrDefaultAsync(row => row.MatchId == id, token);
        if (existing is not null)
        {
            return existing.Team1Penalty == team1Penalty && existing.Team2Penalty == team2Penalty
                ? new(true, "SportsmanshipAlreadyConfirmed", match.SeasonId)
                : Fail("SportsmanshipImmutable");
        }
        context.MatchSportsmanshipConfirmations.Add(new()
        {
            MatchId = id,
            Team1Penalty = team1Penalty,
            Team2Penalty = team2Penalty,
            ConfirmedAt = UtcNow(),
            ConfirmedBy = actor
        });
        await context.SaveChangesAsync(token);
        return new(true, "SportsmanshipConfirmed", match.SeasonId);
    }, token);

    public Task<MatchIntegrationResult> RecordResultAsync(
        int id,
        int score1,
        int score2,
        int? winner,
        int actor,
        CancellationToken token = default) =>
        RecordResultAsync(id, new MatchResultCommand(score1, score2, winner), actor, token);

    public Task<MatchIntegrationResult> RecordResultAsync(
        int id,
        MatchResultCommand request,
        int actor,
        CancellationToken token = default) =>
        RunAsync(
            id,
            actor,
            false,
            async (m, season) =>
        {
            var isGroup = m.GroupName is not null || m.BracketType == "ROUND_ROBIN";
            if (request.CompetitiveScore is { } score)
            {
                if (request.Kind != "NORMAL"
                    || score.HomeCards?.IsValid == false
                    || score.AwayCards?.IsValid == false
                    ||
                    (!isGroup && (score.HomeCards is not null || score.AwayCards is not null)))
                {
                    return Fail("InvalidCardsOrMatchStage");
                }
                if (isGroup ? score.PenaltiesHome.HasValue
                    || score.PenaltiesAway.HasValue : request.Team1Score != request.Team2Score)
                {
                    return Fail("UnexpectedPenalties");
                }
            }
            if (!isGroup && (m.UsesTournamentEngine || request.CompetitiveScore is not null)
                &&
                request.Kind == "NORMAL"
                && request.Team1Score is int home
                && request.Team2Score is int away
                && home == away)
            {
                try
                {
                    var decision = TournamentEngine.DecideKnockout(new(
                        m.Id,
                        MatchStage.Knockout,
                        0,
                        m.Team1 ?? 0,
                        m.Team2 ?? 0),
                        new(
                            home,
                            away,
                            request.CompetitiveScore?.PenaltiesHome,
                            request.CompetitiveScore?.PenaltiesAway));
                    if (request.TieBreakWinnerTeamId is int claimed && claimed != decision.WinnerTeamId)
                    {
                        return Fail("WinnerConflict");
                    }
                    request = request with { TieBreakWinnerTeamId = decision.WinnerTeamId, TieBreakType = "PENALTIES" };
                }
                catch (ArgumentException)
                {
                    return Fail("DecisivePenaltiesRequired");
                }
            }
            var (kind, outcome, winner, error) = Classify(m, request);
            if (error is not null)
            {
                return Fail(error);
            }
            var history = await store.HistoryAsync(id, token);
            if (m.Status == "COMPLETED")
            {
                if (m.Kind != kind
                    || m.Outcome != outcome?.ToString()
                    || m.Score1 != request.Team1Score
                    || m.Score2 != request.Team2Score
                    ||
                    m.CompetitiveScore != request.CompetitiveScore
                    || m.Winner != winner
                    || m.ForfeitingTeam != request.ForfeitingTeamId
                    || m.Reason != request.Reason
                    ||
                    m.TieBreakType != request.TieBreakType
                    || m.TieBreakWinner != request.TieBreakWinnerTeamId)
                {
                    return Fail("ResultConflict");
                }
                return await EvidenceValidAsync(
                    m,
                    history,
                    false,
                    token) ? new(
                    true,
                    "AlreadyProcessed",
                    m.SeasonId) : Fail("HistoryConflict");
            }
            if (m.TournamentStatus != "ONGOING" &&
                !(m.TournamentStatus == "PAUSED" && m.Status == "IN_PROGRESS" && kind != "WALKOVER"))
            {
                return Fail("TournamentNotOngoing");
            }
            var walkover = kind == "WALKOVER";
            var forfeit = kind == "FORFEIT";
            if (walkover)
            {
                if (m.Status != "SCHEDULED"
                    || m.StartedAt is not null
                    || m.StartedBy is not null
                    || m.SeasonId is not null
                    ||
                    m.StartVersion is not null
                    || m.RosterCount is not null
                    || history.Count != 0)
                {
                    return Fail("WalkoverRequiresUnstartedMatch");
                }
                if ((await store.RosterAsync(m, token)).Count == 0)
                {
                    return Fail("InvalidFrozenRoster");
                }
            }
            else
            {
                if (m.Status != "IN_PROGRESS"
                    || m.StartedAt is null
                    || m.StartedBy is null
                    || m.ProcessedAt is not null
                    || m.AuditedAt is not null)
                {
                    return Fail("MatchNotInProgress");
                }
                if (m.Ranked && !ValidSeason(m, season))
                {
                    return Fail("InvalidOrClosedSeason");
                }
                if (!m.Ranked && m.SeasonId is not null)
                {
                    return Fail("InvalidProvenance");
                }
                if (!ValidRoster(
                    m,
                    history,
                    await store.RosterAsync(m, token))
                    || history.Any(p => p.Result != "PENDING"
                    || p.Before is not null
                    ||
                    p.After is not null
                    || p.Delta != 0
                    || p.BeforeTier is not null
                    || p.AfterTier is not null))
                {
                    return Fail("HistoryConflict");
                }
                if (isGroup && !await context.MatchSportsmanshipConfirmations.AsNoTracking()
                    .AnyAsync(row => row.MatchId == id, token))
                {
                    return Fail("SportsmanshipRequired");
                }
            }
            var ranks = new List<UserSportRank>();
            if (m.Ranked && !walkover)
            {
                foreach (var p in history.OrderBy(p => p.UserId))
                {
                    var locked = await context.UserSportRanks
                        .FromSqlInterpolated($"SELECT * FROM UserSportRanks WHERE SportId={m.SportId} AND UserId={p.UserId} FOR UPDATE")
                        .AsTracking()
                        .ToListAsync(token);
                    if (locked.Count != 1)
                    {
                        return Fail("RegisteredRanksRequired");
                    }
                    if (locked[0].RankTier != RankTierCalculator.Calculate(locked[0].RatingPoints))
                    {
                        return Fail("InconsistentExistingRank");
                    }
                    var enrollment = await context.UserSeasonEnrollments
                        .AsNoTracking()
                        .SingleOrDefaultAsync(e => e.SeasonId == m.SeasonId
                            && e.UserId == p.UserId, token);
                    if (enrollment is null
                        || !enrollment.Matches(season!, locked[0])
                        || enrollment.EnrolledAt > m.StartedAt)
                    {
                        return Fail("ValidEnrollmentRequired");
                    }
                    ranks.Add(locked[0]);
                }
            }
            IReadOnlyDictionary<int, int>? deltas = null;
            if (m.Ranked && !walkover && !forfeit)
            {
                deltas = await ratingPolicy.CalculateAsync(new(id, m.SportId, m.Team1!.Value, m.Team2!.Value, winner,
                    history.Select(p =>
                    {
                        var r = ranks.Single(r => r.UserId == p.UserId);
                        return new MatchRatingPlayer(p.UserId, p.TeamId, r.RatingPoints, r.RankTier);
                    }).ToArray(), outcome), token);
                if (string.IsNullOrWhiteSpace(ratingPolicy.PolicyId) || deltas is null)
                {
                    return Fail("RankedRatingPolicyUnapproved");
                }
                if (deltas.Count != history.Count || history.Any(p => !deltas.ContainsKey(p.UserId)))
                {
                    return Fail("InvalidRatingAllocation");
                }
            }
            var now = UtcNow();
            if (m.StartedAt > now)
            {
                return Fail("InvalidResultTime");
            }
            foreach (var p in history)
            {
                var result = forfeit ? "FORFEIT" : outcome == EloOutcome.Draw ? "DRAW" : p.TeamId == winner ? "WIN" : "LOSS";
                var r = ranks.SingleOrDefault(r => r.UserId == p.UserId);
                var before = r?.RatingPoints;
                var tier = r?.RankTier.ToString();
                var delta = deltas?[p.UserId] ?? 0;
                if (r is not null && !forfeit)
                {
                    r.RatingPoints = checked(r.RatingPoints + delta);
                    r.RankTier = RankTierCalculator.Calculate(r.RatingPoints);
                    r.RankedMatches = checked(r.RankedMatches + 1);
                    if (result == "WIN")
                    {
                        r.Wins = checked(r.Wins + 1);
                    }
                    else if (result == "LOSS")
                    {
                        r.Losses = checked(r.Losses + 1);
                    }
                    else
                    {
                        r.Draws = checked(r.Draws + 1);
                    }
                    r.UpdatedAt = now;
                }
                await store.ExecuteAsync(
                    """
                    UPDATE match_participants SET result=@result,rating_before=@before,rating_change=@delta,rating_after=@after,
                    rank_tier_before=@tb,rank_tier_after=@ta WHERE id=@id AND result='PENDING'
                    """,
                    ("@result", result),
                    ("@before", before),
                    ("@delta", delta),
                    ("@after", r?.RatingPoints),
                    ("@tb", tier),
                    ("@ta", r?.RankTier.ToString()),
                    ("@id", p.Id));
            }
            var sequence = m.Ranked && !walkover ? season!.AllocateResultSequence() : (long?)null;
            await context.SaveChangesAsync(token);
            await store.CompleteResultAsync(m, request, kind, outcome?.ToString(), winner, actor, now,
                walkover || forfeit ? AdministrativePolicy : m.Ranked ? ratingPolicy.PolicyId : null, sequence);
            if (winner.HasValue)
            {
                await AdvanceAsync(m, m.NextMatch, m.NextSlot, winner.Value, now, token);
                if (m.LoserNext.HasValue)
                {
                    await AdvanceAsync(
                        m,
                        m.LoserNext,
                        m.LoserSlot,
                        winner == m.Team1 ? m.Team2!.Value : m.Team1!.Value,
                        now,
                        token);
                }
            }
            if (m.GroupName is not null)
            {
                await new TournamentBracketStore(context).AdvanceGroupsAsync(m.TournamentId);
            }
            return new(true, "Processed", m.SeasonId);
        },
            token);

    private static (string Kind, EloOutcome? Outcome, int? Winner, string? Error) Classify(
        MatchRecord m,
        MatchResultCommand r)
    {
        (string, EloOutcome?, int, string?) Bad(string e) => ("", null, 0, e);
        if (m.Team1 is null || m.Team2 is null || m.Team1 == m.Team2)
        {
            return Bad("InvalidTeams");
        }
        if (m.BracketType is not ("SINGLE_ELIMINATION" or "ROUND_ROBIN"))
        {
            return Bad("UnsupportedBracket");
        }
        bool Side(int? id) => id == m.Team1 || id == m.Team2;
        if (r.Kind is "WALKOVER" or "FORFEIT")
        {
            if (!Side(r.ForfeitingTeamId)
                || string.IsNullOrWhiteSpace(r.Reason)
                || r.Reason.Length > 500
                || r.Team1Score is not null
                ||
                r.Team2Score is not null
                || r.TieBreakWinnerTeamId is not null
                || r.TieBreakType is not null)
            {
                return Bad("AdministrativeResultRequiresTeamAndReasonWithoutScores");
            }
            var winner = r.ForfeitingTeamId == m.Team1 ? m.Team2.Value : m.Team1.Value;
            return r.WinnerTeamId is not null
                && r.WinnerTeamId != winner ? Bad("WinnerConflict") : (r.Kind, null, winner, null);
        }
        if (r.Kind != "NORMAL"
            || r.Team1Score is null or < 0
            || r.Team2Score is null or < 0
            || r.ForfeitingTeamId is not null
            || r.Reason is not null)
        {
            return Bad("InvalidScoreOrResultKind");
        }
        if (r.Team1Score == r.Team2Score)
        {
            // Every supported Single Elimination draw needs a decision, including the final.
            if (m.GroupName is not null || m.BracketType == "ROUND_ROBIN")
            {
                return r.WinnerTeamId is null && r.TieBreakWinnerTeamId is null && r.TieBreakType is null
                    ? ("DRAW", EloOutcome.Draw, null, null) : Bad("UnexpectedTieBreak");
            }
            if (!Side(r.TieBreakWinnerTeamId)
                || string.IsNullOrWhiteSpace(r.TieBreakType)
                || r.TieBreakType.Length > 50)
            {
                return Bad("TieBreakRequired");
            }
            if (r.WinnerTeamId is not null && r.WinnerTeamId != r.TieBreakWinnerTeamId)
            {
                return Bad("WinnerConflict");
            }
            return ("DRAW_WITH_TIEBREAK", EloOutcome.Draw, r.TieBreakWinnerTeamId!.Value, null);
        }
        if (r.TieBreakWinnerTeamId is not null || r.TieBreakType is not null)
        {
            return Bad("UnexpectedTieBreak");
        }
        var outcome = r.Team1Score > r.Team2Score ? EloOutcome.TeamAWin : EloOutcome.TeamBWin;
        var decisive = outcome == EloOutcome.TeamAWin ? m.Team1.Value : m.Team2.Value;
        return r.WinnerTeamId is not null
            && r.WinnerTeamId != decisive ? Bad("WinnerConflict") : ("NORMAL_WIN_LOSS", outcome, decisive, null);
    }

    private async Task AdvanceAsync(
        MatchRecord m,
        int? nextId,
        string? nextSlot,
        int winner,
        DateTime now,
        CancellationToken token)
    {
        if (nextId is null)
        {
            return;
        }
        if (nextId == m.Id || nextSlot is not ("TEAM1" or "TEAM2"))
        {
            throw new InvalidOperationException("Invalid bracket linkage.");
        }
        var next = await store.FindAsync(nextId.Value, true, token);
        if (next is null
            || next.TournamentId != m.TournamentId
            || next.Status != "SCHEDULED"
            || next.StartedAt is not null)
        {
            throw new InvalidOperationException("Next bracket match cannot accept this winner.");
        }
        var existing = nextSlot == "TEAM1" ? next.Team1 : next.Team2;
        if (existing is not null && existing != winner)
        {
            throw new InvalidOperationException("Next bracket slot is occupied.");
        }
        var column = nextSlot == "TEAM1" ? "tournament_team1_id" : "tournament_team2_id";
        await store.ExecuteAsync(
            $"UPDATE matches SET {column}=@winner,updated_at=@now WHERE id=@id AND status='SCHEDULED'",
            ("@winner", winner),
            ("@now", now),
            ("@id", next.Id));
    }

    private async Task<MatchIntegrationResult> RunAsync(
        int id,
        int actor,
        bool start,
        Func<MatchRecord, RankSeason?, Task<MatchIntegrationResult>> action,
        CancellationToken token)
    {
        if (context.Database.CurrentTransaction is not null || context.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException("Match processing requires a clean unit of work.");
        }
        context.ChangeTracker.Clear();
        var hint = await store.FindAsync(id, false, token);
        if (hint is null)
        {
            return Fail("MatchNotFound");
        }
        await using var tx = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        try
        {
            await RankSeasonWriteLock.AcquireAsync(context, hint.SportId, token);
            if (!await context.Users.AnyAsync(u => u.Id == actor
                && u.Status == UserStatus.Active
                && u.UserRoles.Any(ur => ur.Role.RolePermissions.Any(p => p.Permission.Name == Permissions.ManageMatches)), token))
            {
                return Fail("Forbidden");
            }
            var fresh = await store.FindAsync(id, false, token);
            if (fresh is null || fresh.SportId != hint.SportId)
            {
                return Fail("InvalidProvenance");
            }
            int? seasonId = start
                && fresh.Ranked ? await context.RankSeasons
                .Where(s => s.SportId == fresh.SportId
                    && s.Status == RankSeasonStatus.ACTIVE)
                .Select(s => (int?)s.Id)
                .SingleOrDefaultAsync(token) : fresh.SeasonId;
            RankSeason? season = null;
            if (seasonId is not null)
            {
                season = (await context.RankSeasons
                    .FromSqlInterpolated($"SELECT * FROM RankSeasons WHERE Id={seasonId} FOR UPDATE")
                    .AsTracking()
                    .ToListAsync(token)).SingleOrDefault();
            }
            var m = await store.FindAsync(id, true, token);
            if (m is not null && !await ContractVenueScope.CanOperateMatch(context, actor, id, UtcNow(), token))
            {
                return Fail("Forbidden");
            }
            if (m is null || m.SportId != fresh.SportId || m.SeasonId != fresh.SeasonId)
            {
                return Fail("InvalidProvenance");
            }
            await using (var round = store.Command(
                "SELECT COUNT(*) FROM tournament_rounds WHERE id=(SELECT round_id FROM matches WHERE id=@id) AND tournament_id=@t",
                ("@id", id),
                ("@t", m.TournamentId)))
                if (Convert.ToInt32(await round.ExecuteScalarAsync(token)) != 1)
                {
                    return Fail("InvalidTournamentRound");
                }
            var result = await action(m, season);
            if (result.Success)
            {
                await tx.CommitAsync(token);
            }
            return result;
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            throw;
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
    }

    internal static bool ValidSeason(
        MatchRecord m,
        RankSeason? s,
        bool includeClosed = false) =>
        s is not null
        && s.Id == m.SeasonId
        && s.SportId == m.SportId
        &&
        (s.Status is RankSeasonStatus.ACTIVE or RankSeasonStatus.CLOSING
            || includeClosed
            && s.Status == RankSeasonStatus.CLOSED)
        && m.StartVersion is > 0
        &&
        (s.Status == RankSeasonStatus.ACTIVE ? m.StartVersion == s.Version : m.StartVersion < s.Version)
        && m.StartedAt >= s.StartAt
        && m.StartedAt < s.EndAt;

    private static bool ValidRoster(MatchRecord m, List<MatchHistory> h, List<MatchRosterPlayer> roster) =>
        m.RosterCount is > 0 && h.Count == m.RosterCount && h
            .Select(p => p.UserId)
            .Distinct()
            .Count() == h.Count
            &&
        h.Any(p => p.TeamId == m.Team1)
            && h.Any(p => p.TeamId == m.Team2)
            && h.All(p => roster.Count(r => r.UserId == p.UserId
            && r.TournamentTeamId == p.TeamId) == 1);

    public Task<bool> EvidenceValidAsync(
        MatchRecord m,
        List<MatchHistory> history,
        bool verifyPolicy,
        CancellationToken token = default) =>
        EvidenceCoreAsync(m, history, verifyPolicy, () => store.RosterAsync(m, token), token);
    internal Task<bool> EvidenceCapturedAsync(
        MatchEvidenceRow row,
        bool verifyPolicy,
        CancellationToken token) =>
        EvidenceCoreAsync(row.Match, row.History, verifyPolicy, () => Task.FromResult(row.Roster), token);
    private async Task<bool> EvidenceCoreAsync(
        MatchRecord m,
        List<MatchHistory> history,
        bool verifyPolicy,
        Func<Task<List<MatchRosterPlayer>>> roster,
        CancellationToken token)
    {
        if (m.Status != "COMPLETED"
            || m.RecordedAt is null
            || m.EndedAt != m.RecordedAt
            || m.AuditedAt != m.RecordedAt
            || m.RecordedBy is null
            || m.Team1 is null
            || m.Team2 is null
            || m.Team1 == m.Team2)
        {
            return false;
        }
        var admin = m.Kind is "WALKOVER" or "FORFEIT";
        var expected = Classify(m, new(
            m.Score1,
            m.Score2,
            m.Winner,
            admin ? m.Kind! : "NORMAL",
            m.TieBreakWinner,
            m.TieBreakType,
            m.ForfeitingTeam,
            m.Reason));
        if (expected.Error is not null
            || expected.Kind != m.Kind
            || expected.Outcome?.ToString() != m.Outcome
            || expected.Winner != m.Winner)
        {
            return false;
        }
        if (m.Kind == "DRAW_WITH_TIEBREAK")
        {
            if (m.TieBreakActor != m.RecordedBy || m.TieBreakAt != m.RecordedAt)
            {
                return false;
            }
        }
        else if (m.TieBreakAt is not null || m.TieBreakActor is not null)
        {
            return false;
        }
        if (m.Kind == "WALKOVER")
        {
            return m.StartedAt is null
                && m.StartedBy is null
                && m.SeasonId is null
                && m.StartVersion is null
                && m.RosterCount is null
                && history.Count == 0
                && m.ProcessedAt is null
                && m.ResultSequence is null
                && m.PolicyId == AdministrativePolicy;
        }
        if (m.StartedAt is null
            || m.StartedBy is null
            || m.EndedAt < m.StartedAt
            || !ValidRoster(
            m,
            history,
            await roster()))
        {
            return false;
        }
        if (history.Any(p => p.Result != (m.Kind == "FORFEIT" ? "FORFEIT" : expected.Outcome == EloOutcome.Draw ? "DRAW" : p.TeamId == m.Winner ? "WIN" : "LOSS")))
        {
            return false;
        }
        if (admin && (m.PolicyId != AdministrativePolicy || m.ProcessedAt is not null))
        {
            return false;
        }
        if (!m.Ranked)
        {
            return m.SeasonId is null
                && m.StartVersion is null
                && m.ProcessedAt is null
                && (admin
                || m.PolicyId is null)
                && history.All(p => p.Before is null
                && p.After is null
                && p.Delta == 0
                && p.BeforeTier is null
                && p.AfterTier is null);
        }
        if (m.SeasonId is null
            || m.StartVersion is not > 0
            || m.ResultSequence is not > 0
            || (!admin
            && m.ProcessedAt != m.RecordedAt)
            || string.IsNullOrWhiteSpace(m.PolicyId)
            || history.Any(p => p.Before is null
            || p.After is null
            ||
            (long)p.Before + p.Delta != p.After
            || p.BeforeTier != RankTierCalculator.Calculate(p.Before.Value).ToString()
            || p.AfterTier != RankTierCalculator.Calculate(p.After.Value).ToString()))
        {
            return false;
        }
        if (admin)
        {
            return history.All(p => p.Delta == 0 && p.Before == p.After && p.BeforeTier == p.AfterTier);
        }
        if (!verifyPolicy)
        {
            return true;
        }
        if (m.PolicyId != ratingPolicy.PolicyId)
        {
            return false;
        }
        var deltas = await ratingPolicy.CalculateAsync(new(
            m.Id,
            m.SportId,
            m.Team1!.Value,
            m.Team2!.Value,
            m.Winner,
            history
                .Select(p => new MatchRatingPlayer(
                p.UserId,
                p.TeamId,
                p.Before!.Value,
                RankTierCalculator.Calculate(p.Before.Value)))
                .ToArray(),
            expected.Outcome), token);
        return deltas is not null
            && deltas.Count == history.Count
            && history.All(p => deltas.TryGetValue(p.UserId, out var d)
            && d == p.Delta);
    }
    private DateTime UtcNow()
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return new(now.Ticks - now.Ticks % 10, DateTimeKind.Utc);
    }
    private static MatchIntegrationResult Fail(string code) => new(false, code);
}
