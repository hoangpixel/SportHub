using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Domain.Ranking;
using SportHub.API.Domain.Tournament;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Services;
using Team = SportHub.API.Entities.Team;
using Entrant = SportHub.API.Domain.Tournament.Team;

namespace SportHub.API.Data.Seed;

internal sealed partial class DevelopmentQaWorkflowSeeder
{
    private static readonly TournamentOptions CompetitionFormat = new(FourTeams: FourTeamMode.Knockout);

    public async Task SeedCompetitionAsync()
    {
        var rankStart = now.AddDays(-5);
        foreach (var sport in new[] { football, badminton, pickleball })
            for (var index = 0; index < players.Count; index++)
            {
                var rating = sport == football && index < 8 ? 40 + index * 75 : 0;
                db.UserSportRanks.Add(new UserSportRank(players[index].Id, sport.Id)
                {
                    RatingPoints = rating, RankTier = RankTierCalculator.Calculate(rating), CreatedAt = rankStart, UpdatedAt = rankStart
                });
            }

        var current = new RankSeason(football.Id, 1, "[QA] Mùa bóng đá đang diễn ra", now.AddDays(-2), now.AddDays(25), rankStart);
        var upcoming = new RankSeason(football.Id, 2, "[QA] Mùa bóng đá kế tiếp", current.EndAt, current.EndAt.AddDays(30), rankStart);
        db.RankSeasons.AddRange(current, upcoming);
        await db.SaveChangesAsync(token);
        db.RankSeasonLifecycleAudits.AddRange(
            new RankSeasonLifecycleAudit(current, null, 0, "MANUAL", admin.Id, rankStart),
            new RankSeasonLifecycleAudit(upcoming, null, 0, "MANUAL", admin.Id, rankStart));
        await db.SaveChangesAsync(token);
        await RankSeasonWriteLock.AcquireAsync(db, football.Id, token);
        await new SeasonEnrollmentService(db, clock).ActivateLockedAsync(current, current.Version, token);
        db.RankSeasonLifecycleAudits.Add(new RankSeasonLifecycleAudit(current, RankSeasonStatus.UPCOMING, 1, "MANUAL", admin.Id,
            current.EnrollmentActivatedAt!.Value));
        await db.SaveChangesAsync(token);
        var footballRanks = await db.UserSportRanks.Where(rank => rank.SportId == football.Id).ToDictionaryAsync(rank => rank.UserId, token);

        await AddTournamentAsync("[QA] Giải nháp", "DRAFT", Today.AddDays(12), Today.AddDays(18));
        var registration = await AddTournamentAsync("[QA] Giải mở đăng ký", "REGISTRATION_OPEN", Today.AddDays(6), Today.AddDays(11));
        await AddRegistrationAsync(registration, teams[0], "APPROVED", 1, footballRanks);
        await AddRegistrationAsync(registration, teams[1], "PENDING", null, footballRanks);
        await AddRegistrationAsync(registration, teams[2], "REJECTED", null, footballRanks);

        var bracketStore = new TournamentBracketStore(db);
        foreach (var (name, ranked, matchDate) in new[]
        {
            ("[QA] Giải Elo có lịch", true, Today.AddDays(1)),
            ("[QA] Giải phong trào có lịch", false, Today.AddDays(2))
        })
        {
            var tournament = await AddTournamentAsync(name, "REGISTRATION_CLOSED", Today, Today.AddDays(5), ranked);
            var entrants = new List<Entrant>();
            foreach (var (team, index) in teams.Select((team, index) => (team, index)))
                entrants.Add(new Entrant(await AddRegistrationAsync(tournament, team, "APPROVED", index + 1, footballRanks), index));

            await bracketStore.InsertTournamentPlanAsync(tournament, TournamentEngine.Create(entrants, CompetitionFormat));
            var rounds = await bracketStore.GetBracketAsync(tournament);
            var openingMatches = rounds.SelectMany(round => round.Matches).Where(match => match.Team1Id.HasValue && match.Team2Id.HasValue).ToArray();
            if (openingMatches.Length != 2) throw new InvalidOperationException("QA bracket must have two playable opening matches.");
            for (var index = 0; index < openingMatches.Length; index++)
            {
                var start = matchDate.AddHours(14 + index * 2);
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE matches SET court_id={footballCourt.Id}, scheduled_start_at={start}, scheduled_end_at={start.AddHours(1)}
                    WHERE id={openingMatches[index].Id}
                    """, token);
            }
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE tournaments SET status='ONGOING', updated_at={now} WHERE id={tournament}", token);
        }
    }

    private async Task<int> AddTournamentAsync(string name, string status, DateTime start, DateTime end, bool ranked = false)
    {
        var open = status == "REGISTRATION_OPEN";
        var registrationStart = open ? Today.AddDays(-2) : start.AddDays(-9);
        var registrationEnd = open ? start.AddDays(-1) : start.AddDays(-2);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO tournaments(sport_id,created_by,name,venue_id,start_date,end_date,registration_start,registration_end,
                max_teams,entry_fee,match_duration_minutes,bracket_type,is_ranked,status,auto_generate_bracket,created_at,format_options)
            VALUES({football.Id},{admin.Id},{name},{venue.Id},{start},{end},{registrationStart},{registrationEnd},
                4,0,60,'SINGLE_ELIMINATION',{ranked},{status},0,{now.AddDays(-10)},{JsonSerializer.Serialize(CompetitionFormat)})
            """, token);
        return await LastIdAsync();
    }

    private async Task<int> AddRegistrationAsync(int tournament, Team team, string status, int? seed,
        IReadOnlyDictionary<int, UserSportRank> ranks)
    {
        var registered = now.AddDays(-2);
        var reviewed = registered.AddHours(1);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO tournament_teams(tournament_id,team_id,registration_status,registered_at,nominated_by)
            VALUES({tournament},{team.Id},'PENDING',{registered},{team.OwnerUserId})
            """, token);
        var registrationId = await LastIdAsync();
        var roster = team.Members.Select(member => ranks[member.UserId]).OrderBy(rank => rank.UserId).ToArray();
        foreach (var rank in roster)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO tournament_roster_nominations(tournament_team_id,user_id,nominated_by,nominated_at)
                VALUES({registrationId},{rank.UserId},{team.OwnerUserId},{registered})
                """, token);
            if (status == "APPROVED")
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO tournament_team_members(tournament_team_id,tournament_id,user_id,rating_points_snapshot,rank_tier_snapshot,registered_at)
                    VALUES({registrationId},{tournament},{rank.UserId},{rank.RatingPoints},{rank.RankTier.ToString()},{reviewed})
                    """, token);
        }

        if (status == "APPROVED")
        {
            var hash = TournamentRosterIntegrity.Hash(roster.Select(rank => (rank.UserId, rank.RatingPoints, rank.RankTier.ToString())));
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE tournament_teams SET registration_status='APPROVED',seed_number={seed},reviewed_by={admin.Id},
                    reviewed_at={reviewed},roster_frozen_at={reviewed},roster_count={roster.Length},roster_hash={hash} WHERE id={registrationId}
                """, token);
        }
        else if (status == "REJECTED")
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE tournament_teams SET registration_status='REJECTED',reviewed_by={admin.Id},reviewed_at={reviewed} WHERE id={registrationId}
                """, token);
        return registrationId;
    }

    private async Task<int> LastIdAsync()
    {
        await using var command = sql.Command("SELECT LAST_INSERT_ID()");
        return Convert.ToInt32(await command.ExecuteScalarAsync(token));
    }
}
