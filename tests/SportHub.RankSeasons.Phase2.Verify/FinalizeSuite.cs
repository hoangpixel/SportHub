using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.API.Domain.Ranking;
using SportHub.API.DTOs.Rank;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;

namespace SportHub.RankSeasons.Phase2.Verify;

internal sealed record RankState(int Id, int UserId, int SportId, int RatingPoints, RankTier Tier,
    int Matches, int Wins, int Losses, int Draws, DateTime UpdatedAt, DateTime CreatedAt);
internal sealed record SeasonState(RankSeasonStatus Status, int Version, DateTime? ClosedAt, DateTime? UpdatedAt);

internal sealed class FinalizeSuite(string connection, FixtureRegistry registry, string registryPath)
{
    public IEnumerable<(string Name, Func<Task> Test)> Cases()
    {
        yield return ("A/B/C/D: snapshot, 50% reset, other sport isolation and idempotent retry", ResetAndSnapshot);
        yield return ("E: two contexts finalize concurrently exactly once", ConcurrentFinalize);
        yield return ("F: fault after snapshot INSERT rolls back reset/CLOSED; retry succeeds", Rollback);
        yield return ("G: invalid states, default gate, integrity conflict and dirty caller fail safely", InvalidFinalize);
        yield return ("H: 65 participants, tied ratings ordered by UserId, positions 1..N", Ranking);
        yield return ("I: zero, odd, negative, int boundaries and empty Sport", Edges);
        yield return ("J: Auth/User/Sport, Team/Invitations, Venue/Support regression in rollback transaction",
            () => ModuleRegression.VerifyAsync(connection, registry, registryPath));
    }

    private AppDbContext Context() => FixtureRegistry.Context(connection);
    private RankSeasonFinalizeService Service(AppDbContext context, ISeasonMatchCompletionGate? gate = null, TimeProvider? clock = null) =>
        new(context, gate ?? new FixtureMatchCompletionGate(registry, context), clock ?? TimeProvider.System);
    private Task<FixtureGroup> Create(string name, int[] ratings, int extraUsers = 0) =>
        registry.CreateAsync(name, ratings, connection, registryPath, extraUsers);

    private async Task<List<RankState>> Ranks(int sport)
    {
        await using var context = Context();
        return await context.UserSportRanks.AsNoTracking().Where(r => r.SportId == sport).OrderBy(r => r.Id)
            .Select(r => new RankState(r.Id, r.UserId, r.SportId, r.RatingPoints, r.RankTier,
                r.RankedMatches, r.Wins, r.Losses, r.Draws, r.UpdatedAt, r.CreatedAt)).ToListAsync();
    }

    private async Task<SeasonState> State(int season)
    {
        await using var context = Context();
        return await context.RankSeasons.AsNoTracking().Where(s => s.Id == season)
            .Select(s => new SeasonState(s.Status, s.Version, s.ClosedAt, s.UpdatedAt)).SingleAsync();
    }

    internal static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private async Task AssertFinalized(FixtureGroup group, List<RankState> originals, SeasonFinalizeResult result)
    {
        await using var context = Context();
        var ranks = await Ranks(group.SportId);
        var snapshots = await context.UserSeasonRankResults.AsNoTracking().Where(r => r.SeasonId == group.SeasonId)
            .OrderBy(r => r.FinalPosition).ToListAsync();
        var ordered = originals.OrderByDescending(r => r.RatingPoints).ThenBy(r => r.UserId).ToArray();
        Check(result.Outcome == SeasonFinalizeOutcome.Finalized && result.SnapshotCount == originals.Count, "Wrong finalize outcome/count.");
        Check(snapshots.Count == originals.Count && ranks.Count == originals.Count, "Ranks/snapshots were omitted or invented.");
        for (var index = 0; index < ordered.Length; index++)
        {
            var old = ordered[index];
            var snapshot = snapshots[index];
            var rank = ranks.Single(r => r.Id == old.Id);
            var expectedRating = SeasonRatingCalculator.Calculate(old.RatingPoints);
            Check(snapshot.UserId == old.UserId && snapshot.FinalPosition == index + 1, "Snapshot ordering differs from contract.");
            Check(snapshot.FinalRating == old.RatingPoints && snapshot.FinalTier == old.Tier, "Snapshot rating/tier differs from original.");
            Check(snapshot.RankedMatches == old.Matches && snapshot.Wins == old.Wins && snapshot.Losses == old.Losses && snapshot.Draws == old.Draws,
                "Snapshot statistics differ from original.");
            Check(snapshot.NextSeasonInitialRating == expectedRating, "Snapshot next rating differs from formula.");
            Check(snapshot.ArchivedAt == result.ClosedAt && snapshot.ArchivedAt.Kind == DateTimeKind.Utc,
                $"Snapshot timestamp mismatch: stored={snapshot.ArchivedAt:O}; result={result.ClosedAt:O}");
            Check(rank.RatingPoints == expectedRating && rank.Tier == RankTierCalculator.Calculate(expectedRating) &&
                rank.Matches == old.Matches && rank.Wins == old.Wins && rank.Losses == old.Losses && rank.Draws == old.Draws &&
                rank.UpdatedAt == result.ClosedAt && rank.CreatedAt == old.CreatedAt, "Rank reset is incomplete or wrong.");
        }
        var state = await State(group.SeasonId);
        Check(state.Status == RankSeasonStatus.CLOSED && state.Version == 4 && state.ClosedAt == result.ClosedAt &&
            state.UpdatedAt == result.ClosedAt && state.ClosedAt?.Kind == DateTimeKind.Utc, "CLOSED/version/timestamp is incorrect.");
    }

    private async Task ResetAndSnapshot()
    {
        var group = await Create("reset", [350, 351, 1000], extraUsers: 1);
        var original = await Ranks(group.SportId);
        var football = await Ranks(group.OtherSportId);
        var footballSeason = await State(group.OtherSeasonId);
        await using var context = Context();
        // Force a sub-microsecond clock value so the MySQL precision contract is deterministic.
        var clockValue = DateTimeOffset.UtcNow;
        clockValue = clockValue.AddTicks(7 - clockValue.Ticks % 10);
        var service = Service(context, clock: new FixtureClock(clockValue));
        var result = await service.FinalizeAsync(group.SeasonId);
        Check(result.ClosedAt?.Ticks % 10 == 0, "Service returned a timestamp MySQL datetime(6) cannot represent exactly.");
        await AssertFinalized(group, original, result);
        Check((await Ranks(group.OtherSportId)).SequenceEqual(football) && await State(group.OtherSeasonId) == footballSeason,
            "Football changed while finalizing Badminton.");
        var reset = await Ranks(group.SportId);
        var closed = await State(group.SeasonId);
        // Retry through the actual default-deny gate: CLOSED must return without asking the gate or writing.
        var retry = await Service(context, new UnavailableSeasonMatchCompletionGate()).FinalizeAsync(group.SeasonId);
        Check(retry.Outcome == SeasonFinalizeOutcome.AlreadyFinalized && retry.SnapshotCount == 3 && retry.ClosedAt == result.ClosedAt,
            "CLOSED did not return the persisted completion result.");
        Check(reset.SequenceEqual(await Ranks(group.SportId)) && closed == await State(group.SeasonId), "Retry reset or changed data again.");
        var unregisteredUserId = group.UserIds[^1];
        Check(!await context.UserSportRanks.AnyAsync(r => r.UserId == unregisteredUserId), "Finalize invented a rank for an unregistered user.");
        await using var transaction = await context.Database.BeginTransactionAsync();
        try
        {
            await context.Database.ExecuteSqlInterpolatedAsync($"UPDATE UserSeasonRankResults SET FinalRating=400,NextSeasonInitialRating=200 WHERE SeasonId={group.SeasonId}");
            throw new InvalidOperationException("Snapshot UPDATE was accepted.");
        }
        catch (MySqlException exception) when (exception.Number == 1644) { Console.WriteLine("PASS Immutable trigger rejected UPDATE"); }
        finally { await transaction.RollbackAsync(); }
        await using var snapshotContext = Context();
        Check(await snapshotContext.UserSeasonRankResults.CountAsync(r => r.SeasonId == group.SeasonId) == 3, "Retry inserted duplicate snapshots.");
        var ratings = (await Ranks(group.SportId)).OrderBy(r => r.UserId).Select(r => r.RatingPoints);
        Check(ratings.SequenceEqual(new[] { 175, 175, 500 }), "350/351/1000 reset failed.");
    }

    private async Task ConcurrentFinalize()
    {
        var group = await Create("race", [350, 351, 1000]);
        var original = await Ranks(group.SportId);
        await using var firstContext = Context();
        await using var secondContext = Context();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var gate = new HeldFixtureGate(new FixtureMatchCompletionGate(registry, firstContext));
        var first = Service(firstContext, gate).FinalizeAsync(group.SeasonId, timeout.Token);
        await gate.Entered.Task.WaitAsync(timeout.Token);
        // The first transaction owns the Sport lock while the second request starts.
        var second = Service(secondContext).FinalizeAsync(group.SeasonId, timeout.Token);
        Check(!first.IsCompleted, "First transaction did not hold the fixture lock.");
        gate.Release.TrySetResult();
        var results = await Task.WhenAll(first, second);
        Check(results.Count(r => r.Outcome == SeasonFinalizeOutcome.Finalized) == 1 &&
            results.Count(r => r.Outcome == SeasonFinalizeOutcome.AlreadyFinalized) == 1, "Concurrent finalization was not idempotent.");
        await AssertFinalized(group, original, results.Single(r => r.Outcome == SeasonFinalizeOutcome.Finalized));
        Console.WriteLine("Concurrency outcomes: " + string.Join(", ", results.Select(r => r.Outcome)));
    }

    private async Task Rollback()
    {
        var group = await Create("rollback", [350, 351, 1000]);
        var original = await Ranks(group.SportId);
        var season = await State(group.SeasonId);
        var failure = new FailBeforeClose(group.SeasonId);
        await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL(connection).AddInterceptors(failure).Options);
        try { await Service(context).FinalizeAsync(group.SeasonId); throw new InvalidOperationException("Injected fault did not fire."); }
        catch (InjectedFinalizeFault) { }
        Check(failure.SnapshotsInTransaction == 3, "Fault did not occur after snapshot INSERTs reached MySQL.");
        Check(!context.ChangeTracker.Entries().Any(), "Rolled-back reset entities remained tracked.");
        await context.SaveChangesAsync(); // Must not accidentally persist any rolled-back reset.
        await using var read = Context();
        Check(!await read.UserSeasonRankResults.AnyAsync(r => r.SeasonId == group.SeasonId) &&
            original.SequenceEqual(await Ranks(group.SportId)) && season == await State(group.SeasonId), "Transaction did not fully roll back.");
        Console.WriteLine($"Rollback evidence: {failure.SnapshotsInTransaction} snapshots visible inside failed transaction, 0 after rollback; ranks/version unchanged");
        // Same DbContext can safely retry after its transaction and tracker were cleaned.
        await AssertFinalized(group, original, await Service(context).FinalizeAsync(group.SeasonId));
    }

    private async Task InvalidFinalize()
    {
        var group = await Create("invalid", [350, 351, 1000]);
        var upcoming = await registry.AddUpcomingAsync(group.SportId, connection, registryPath);
        var original = await Ranks(group.SportId);
        var state = await State(group.SeasonId);
        await using (var context = Context())
        {
            Check((await Service(context).FinalizeAsync(-1)).Outcome == SeasonFinalizeOutcome.NotFound, "Missing season was accepted.");
            Check((await Service(context).FinalizeAsync(upcoming)).Outcome == SeasonFinalizeOutcome.InvalidState, "UPCOMING was accepted.");
            Check((await Service(context).FinalizeAsync(group.OtherSeasonId)).Outcome == SeasonFinalizeOutcome.InvalidState, "ACTIVE was accepted.");
            Check((await Service(context, new UnavailableSeasonMatchCompletionGate()).FinalizeAsync(group.SeasonId)).Outcome == SeasonFinalizeOutcome.MatchCompletionBlocked,
                "Runtime gate allowed CLOSING finalize.");
            using var canceled = new CancellationTokenSource();
            canceled.Cancel();
            try { await Service(context).FinalizeAsync(group.SeasonId, canceled.Token); throw new InvalidOperationException("Cancellation ignored."); }
            catch (OperationCanceledException) { }
        }
        await using (var dirty = Context())
        {
            (await dirty.UserSportRanks.FirstAsync(r => r.SportId == group.SportId)).RatingPoints = 999;
            try { await Service(dirty).FinalizeAsync(group.SeasonId); throw new Exception("Dirty caller accepted."); }
            catch (InvalidOperationException exception) when (exception.Message.Contains("clean unit of work")) { }
        }
        Check(original.SequenceEqual(await Ranks(group.SportId)) && state == await State(group.SeasonId), "Rejected call changed ranks/state.");
        await using (var context = Context())
        {
            context.UserSeasonRankResults.Add(new(group.SeasonId, group.UserIds[0], 350, RankTier.GOLD, 1, 7, 4, 2, 1, DateTime.UtcNow));
            await context.SaveChangesAsync();
            Check((await Service(context).FinalizeAsync(group.SeasonId)).Outcome == SeasonFinalizeOutcome.IntegrityConflict, "Partial archive was accepted.");
            Check(await context.UserSeasonRankResults.CountAsync(r => r.SeasonId == group.SeasonId) == 1,
                "Integrity rejection altered the existing snapshot.");
        }
        Check(original.SequenceEqual(await Ranks(group.SportId)) && state == await State(group.SeasonId), "Integrity conflict caused reset.");
    }

    private async Task Ranking()
    {
        var ratings = Enumerable.Range(0, 65).Select(index => index == 64 ? 1000 : 351).ToArray();
        var group = await Create("ranking", ratings);
        var original = await Ranks(group.SportId);
        await using var context = Context();
        var result = await Service(context).FinalizeAsync(group.SeasonId);
        await AssertFinalized(group, original, result);
        Check(result.SnapshotCount == 65, "Top-50 truncation detected.");
    }

    private async Task Edges()
    {
        var group = await Create("edges", [0, 1, -1, -351, int.MinValue, int.MaxValue, 400]);
        var original = await Ranks(group.SportId);
        await using (var context = Context()) await AssertFinalized(group, original, await Service(context).FinalizeAsync(group.SeasonId));
        var empty = await Create("empty", []);
        await using var emptyContext = Context();
        Check((await Service(emptyContext, new UnavailableSeasonMatchCompletionGate()).FinalizeAsync(empty.SeasonId)).Outcome == SeasonFinalizeOutcome.MatchCompletionBlocked,
            "Empty season bypassed the runtime gate.");
        await AssertFinalized(empty, [], await Service(emptyContext).FinalizeAsync(empty.SeasonId));
        Check((await Service(emptyContext).FinalizeAsync(empty.SeasonId)).Outcome == SeasonFinalizeOutcome.AlreadyFinalized,
            "Empty finalized season was not idempotent.");
    }
}

internal sealed class HeldFixtureGate(ISeasonMatchCompletionGate inner) : ISeasonMatchCompletionGate
{
    public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public async Task<bool> IsCompleteAsync(SeasonMatchCompletionRequest season, CancellationToken cancellationToken = default)
    {
        var complete = await inner.IsCompleteAsync(season, cancellationToken);
        Entered.TrySetResult();
        await Release.Task.WaitAsync(cancellationToken);
        return complete;
    }
}

internal sealed class InjectedFinalizeFault : Exception;

internal sealed class FixtureClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

internal sealed class FailBeforeClose(int seasonId) : SaveChangesInterceptor
{
    private bool fired;
    public int SnapshotsInTransaction { get; private set; }
    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        var context = eventData.Context!;
        if (!fired && context.ChangeTracker.Entries<RankSeason>().Any(e => e.Entity.Id == seasonId && e.Entity.Status == RankSeasonStatus.CLOSED))
        {
            await using var command = context.Database.GetDbConnection().CreateCommand();
            command.Transaction = context.Database.CurrentTransaction!.GetDbTransaction();
            command.CommandText = "SELECT COUNT(*) FROM UserSeasonRankResults WHERE SeasonId=@season";
            var parameter = command.CreateParameter();
            parameter.ParameterName = "@season";
            parameter.Value = seasonId;
            command.Parameters.Add(parameter);
            SnapshotsInTransaction = Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken));
            fired = true;
            throw new InjectedFinalizeFault();
        }
        return result;
    }
}
