using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SportHub.API.Data;
using SportHub.API.DTOs.Rank;
using SportHub.API.Enums;
using SportHub.API.Exceptions;

namespace SportHub.API.Services;

public sealed class SeasonLifecycleSchedulerOptions
{
    public const string Section = "RankSeasons:LifecycleScheduler";
    public bool Enabled { get; set; } = false;
    public int PollIntervalSeconds { get; set; } = 60;
    public int BatchSize { get; set; } = 50;
    public int[]? SeasonIds { get; set; }
    public bool IsValid() => PollIntervalSeconds is >= 10 and <= 3600 && BatchSize is >= 1 and <= 100;
}
public sealed record SeasonTickItem(
    int SeasonId,
    int SportId,
    string Action,
    string Outcome,
    bool Changed,
    int? AuditId = null,
    int? Version = null)
{
    public IReadOnlyList<string> Blockers { get; init; } = [];
}
public sealed record SeasonTickReport(
    string InstanceId,
    DateTime StartedAtUtc,
    DateTime CompletedAtUtc,
    bool Enabled,
    bool Cancelled,
    IReadOnlyList<SeasonTickItem> Items);
public sealed class SeasonLifecycleMonitor : IDisposable
{
    private readonly object sync = new();
    private SeasonTickReport? last;
    private readonly Meter meter = new("SportHub.RankSeasons.Lifecycle", "1.0");
    private readonly Counter<long> ticks, transitions, blocked;
    private readonly Histogram<double> duration;
    public SeasonLifecycleMonitor()
    {
        ticks = meter.CreateCounter<long>("rank_season_lifecycle_ticks");
        transitions = meter.CreateCounter<long>("rank_season_lifecycle_transitions");
        blocked = meter.CreateCounter<long>("rank_season_lifecycle_blocked");
        duration = meter.CreateHistogram<double>("rank_season_lifecycle_tick_duration_ms");
    }
    public string InstanceId { get; } = Guid.NewGuid().ToString("N");
    public SeasonTickReport? LastTick
    {
        get
        {
            lock (sync)
                return last;
        }
    }
    public void Record(SeasonTickReport report, double milliseconds)
    {
        lock (sync)
            last = report;
        ticks.Add(1);
        duration.Record(milliseconds);
        foreach (var item in report.Items)
        {
            if (item.Changed)
            {
                transitions.Add(1, new KeyValuePair<string, object?>("action", item.Action));
            }
            else if (item.Outcome.StartsWith("BLOCKED", StringComparison.Ordinal)
                || item.Outcome == "OVERDUE_REQUIRES_REVIEW")
            {
                blocked.Add(1, new KeyValuePair<string, object?>("action", item.Action));
            }
        }
    }
    public void Dispose() => meter.Dispose();
}
// Each instance uses independent DbContexts. The cursor provides fairness; only DB locks decide transitions.
public interface ISeasonLifecycleTickRunner
{ Task<SeasonTickReport> RunOnceAsync(CancellationToken token = default); }
public sealed class SeasonLifecycleTickService(
    IServiceScopeFactory scopes,
    IOptions<SeasonLifecycleSchedulerOptions> options,
    TimeProvider clock,
    SeasonLifecycleMonitor monitor,
    ILogger<SeasonLifecycleTickService> logger,
    RankSeasonRuntimePolicy? runtime = null) : ISeasonLifecycleTickRunner
{
    private int cursor;
    Task<SeasonTickReport> ISeasonLifecycleTickRunner.RunOnceAsync(CancellationToken token) => RunOnceAsync(token);
    public async Task<SeasonTickReport> RunOnceAsync(
        CancellationToken token = default,
        IReadOnlyCollection<int>? sportIds = null)
    {
        token.ThrowIfCancellationRequested();
        if (sportIds is not null && (sportIds.Count == 0 || sportIds.Count > 100 || sportIds.Any(i => i <= 0)))
        {
            throw new ArgumentException("Specify 1 to 100 positive Sport IDs for a scoped tick.");
        }
        var settings = options.Value;
        if (!settings.IsValid())
        {
            throw new OptionsValidationException(
                SeasonLifecycleSchedulerOptions.Section,
                typeof(SeasonLifecycleSchedulerOptions),
                ["Invalid interval/batch bounds."]);
        }
        var start = SeasonEnrollmentService.UtcNow(clock);
        var watch = Stopwatch.StartNew();
        var items = new List<SeasonTickItem>();
        var cancelled = false;
        SeasonTickReport? report = null;
        try
        {
            if (settings.Enabled)
            {
                var now = SeasonEnrollmentService.UtcNow(clock);
                using var readScope = scopes.CreateScope();
                var db = readScope.ServiceProvider.GetRequiredService<AppDbContext>();
                var automaticFinalization = runtime?.GlobalAutomation == true;
                var due = db.RankSeasons
                    .AsNoTracking()
                    .Where(s => s.Status == RankSeasonStatus.UPCOMING
                        && s.StartAt <= now
                        || s.EndAt <= now
                        && (s.Status == RankSeasonStatus.ACTIVE
                            || automaticFinalization
                            && s.Status == RankSeasonStatus.CLOSING));
                if (!automaticFinalization && settings.SeasonIds is not null)
                {
                    due = due.Where(s => settings.SeasonIds.Contains(s.Id));
                }
                if (sportIds is not null)
                {
                    due = due.Where(s => sportIds.Contains(s.SportId));
                }
                var position = Volatile.Read(ref cursor);
                var candidates = await due.Where(s => s.Id > position).OrderBy(s => s.Id).Select(s => new
                {
                    s.Id,
                    s.SportId,
                    s.Status,
                    s.EndAt,
                    s.Version
                }).Take(settings.BatchSize).ToListAsync(token);
                if (candidates.Count < settings.BatchSize)
                {
                    candidates.AddRange(await due
                        .Where(s => s.Id <= position)
                        .OrderBy(s => s.Id)
                        .Select(s => new
                        {
                            s.Id,
                            s.SportId,
                            s.Status,
                            s.EndAt,
                            s.Version
                        })
                        .Take(settings.BatchSize - candidates.Count)
                        .ToListAsync(token));
                }
                foreach (var candidate in candidates)
                {
                    token.ThrowIfCancellationRequested();
                    Volatile.Write(ref cursor, candidate.Id);
                    var action = candidate.Status switch
                    {
                        RankSeasonStatus.UPCOMING => "ACTIVATE",
                        RankSeasonStatus.ACTIVE => "CLOSE",
                        _ => "FINALIZE"
                    };
                    if (candidate.Status == RankSeasonStatus.UPCOMING && now >= candidate.EndAt)
                    {
                        items.Add(new(candidate.Id, candidate.SportId, action, "OVERDUE_REQUIRES_REVIEW", false));
                        continue;
                    }
                    try
                    {
                        using var commandScope = scopes.CreateScope();
                        if (action == "FINALIZE")
                        {
                            var finalizer = commandScope.ServiceProvider.GetRequiredService<RankSeasonFinalizeService>();
                            var finalized = await finalizer.FinalizeScheduledAsync(candidate.Id, token);
                            var changed = finalized.Outcome == SeasonFinalizeOutcome.Finalized;
                            var outcome = finalized.Outcome is SeasonFinalizeOutcome.Finalized or SeasonFinalizeOutcome.AlreadyFinalized
                                ? finalized.Outcome.ToString() : $"BLOCKED_{finalized.Outcome}";
                            items.Add(new(candidate.Id, candidate.SportId, action, outcome, changed, finalized.AuditId)
                            {
                                Blockers = finalized.Blockers
                            });
                            if (changed)
                            {
                                logger.LogInformation(
                                    "Scheduler finalized SeasonId={SeasonId} with AuditId={AuditId}",
                                    candidate.Id,
                                    finalized.AuditId);
                            }
                            continue;
                        }
                        var commands = commandScope.ServiceProvider.GetRequiredService<SeasonLifecycleService>();
                        var result = await commands.AdvanceAsync(
                            candidate.Id,
                            action == "ACTIVATE" ? RankSeasonStatus.ACTIVE : RankSeasonStatus.CLOSING,
                            SeasonLifecycleActor.Scheduler,
                            candidate.Version,
                            token);
                        items.Add(new(
                            candidate.Id,
                            candidate.SportId,
                            action,
                            result.Code,
                            result.Changed,
                            result.AuditId,
                            result.Version));
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (ConflictException e)
                    {
                        var code = e.Message == "OVERDUE_REQUIRES_REVIEW" ? e.Message : "BLOCKED_PRECONDITION";
                        items.Add(new(candidate.Id, candidate.SportId, action, code, false)
                        {
                            Blockers = [e.Message]
                        });
                    }
                    catch (KeyNotFoundException)
                    {
                        items.Add(new(candidate.Id, candidate.SportId, action, "BLOCKED_NOT_FOUND", false));
                    }
                    catch (Exception e)
                    {
                        items.Add(new(candidate.Id, candidate.SportId, action, "BLOCKED_ERROR", false));
                        logger.LogDebug(
                            "SeasonId={SeasonId} lifecycle action={Action} failed with {ErrorType}",
                            candidate.Id,
                            action,
                            e.GetType().Name);
                    }
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            cancelled = true;
            throw;
        }
        finally
        {
            report = new(
                monitor.InstanceId,
                start,
                SeasonEnrollmentService.UtcNow(clock),
                settings.Enabled,
                cancelled,
                items.ToArray());
            monitor.Record(report, watch.Elapsed.TotalMilliseconds);
        }
        return report!;
    }
}
public sealed class SeasonLifecycleWorker(
    ISeasonLifecycleTickRunner ticks,
    IOptions<SeasonLifecycleSchedulerOptions> options,
    ILogger<SeasonLifecycleWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            logger.LogInformation("Rank Season lifecycle scheduler is disabled; no database work scheduled");
            return;
        }
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.PollIntervalSeconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ticks.RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception e)
            {
                logger.LogError("Lifecycle tick failed with {ErrorType}; no unbounded transaction retry", e.GetType().Name);
            }
            try
            {
                if (!await timer.WaitForNextTickAsync(stoppingToken))
                {
                    break;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
