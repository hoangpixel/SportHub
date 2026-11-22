using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SportHub.API.Repositories;
using SportHub.API.Services;

namespace SportHub.API.Data.Seed;

public static class RankSeasonsDemo2026Seeder
{
    public sealed record SeasonPlan(int Number, string Name, DateTime StartAt, DateTime EndAt);
    // Capture once in the durable registry. Replays must NEVER recompute/extend the window.
    public static SeasonPlan Plan(TimeProvider clock, int durationMinutes = 120)
    {
        if (durationMinutes is < 15 or > 1440)
            throw new ArgumentOutOfRangeException(nameof(durationMinutes), "Use 15..1440 real minutes.");
        var utc = clock.GetUtcNow().UtcDateTime;
        var now = new DateTime(utc.Ticks - utc.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
        return new(1, $"Manual demo — {now:yyyy-MM-dd HH:mm} UTC", now.AddMinutes(-5), now.AddMinutes(durationMinutes));
    }

    public static void RequireActivationWindow(SeasonPlan season, TimeProvider clock)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        if (season.Number != 1 || season.StartAt.Kind != DateTimeKind.Utc || season.EndAt.Kind != DateTimeKind.Utc ||
            season.StartAt >= season.EndAt || now < season.StartAt || now >= season.EndAt)
            throw new InvalidOperationException("Demo activation window is unavailable; do not alter an existing plan or clock.");
    }

    internal static async Task SeedAsync(AppDbContext context, int sportId, int actorId,
        IReadOnlyCollection<int> userIds, DemoSeedJournal journal, CancellationToken token)
    {
        // Register BEFORE UPCOMING seasons. Repository blocks registration in inactive season history.
        var rankService = new UserSportRankService(new UserSportRankRepository(context));
        foreach (var userId in userIds.Order())
        {
            journal.Step = $"REGISTER_RANK:{userId}:{sportId}";
            journal.Save();
            var created = await rankService.CreateUserSportRankAsync(userId, sportId);
            var rank = await context.UserSportRanks.AsNoTracking().SingleAsync(r => r.UserId == userId && r.SportId == sportId, token);
            journal.Records.Add(new("UserSportRanks", rank.Id, created));
            journal.Save();
            context.ChangeTracker.Clear();
        }
        var lifecycle = new SeasonLifecycleService(context, new SeasonEnrollmentService(context, TimeProvider.System),
            TimeProvider.System, NullLogger<SeasonLifecycleService>.Instance);
        var season = journal.Season ?? throw new InvalidOperationException("Pinned season plan required.");
        RequireActivationWindow(season, TimeProvider.System);
        {
            journal.Step = $"CREATE_UPCOMING_SEASON:{sportId}:{season.Number}";
            journal.Save();
            var result = await lifecycle.CreateAsync(sportId, season.Number, season.Name,
                season.StartAt, season.EndAt, actorId, token);
            if (!result.Changed || result.Status != "UPCOMING" || result.AuditId is null)
                throw new InvalidOperationException("Unexpected season ownership/state; manual reconciliation required.");
            journal.Records.Add(new("RankSeasons", result.SeasonId, true));
            journal.Records.Add(new("RankSeasonLifecycleAudits", result.AuditId.Value, true));
            journal.Save();
        }
        // No Advance/Finalize, clock replacement, result inserts or Elo setters.
        // Owner activates/closes through the normal API with real time and current DB grants.
    }
}
