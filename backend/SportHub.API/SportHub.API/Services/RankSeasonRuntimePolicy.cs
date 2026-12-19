using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SportHub.API.Data;
using SportHub.API.Helpers;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

// Deployment policy, independent of candidate evidence and authorization.
public sealed class RankSeasonRuntimePolicy
{
    public const string Section = "RankSeasons:Finalization";
    public const string LocalDevelopmentMode = "LocalDevelopment";
    public const string ControlledE2EMode = "ControlledE2E";
    public const string ProductionMode = "Production";
    public bool ControlledEnabled { get; }
    public bool GlobalAutomation => Mode is LocalDevelopmentMode or ProductionMode;
    public bool ProductionFinalizeEnabled => Mode == ProductionMode;
    public bool SchedulerAllowed => GlobalAutomation || Mode == ControlledE2EMode;
    public string Mode { get; }
    public string Server { get; }
    public string Database { get; }
    public uint Port { get; }
    public string Username { get; }
    public int? ManualSportId { get; }
    public IReadOnlySet<int> SeasonIds { get; }

    public RankSeasonRuntimePolicy(IConfiguration? configuration, IHostEnvironment? environment)
    {
        var mode = configuration?[$"{Section}:Mode"] ?? "Disabled";
        Mode = mode;
        if (mode is not ("Disabled" or ControlledE2EMode or "ControlledManualSandbox" or LocalDevelopmentMode or ProductionMode))
        {
            throw new InvalidOperationException("Invalid Rank Seasons finalization mode.");
        }
        ControlledEnabled = mode != "Disabled";
        var target = ControlledEnabled
            ? DatabaseConfiguration.ParseMySqlTarget(configuration?.GetConnectionString("DefaultConnection"))
            : null;
        Server = target?.Server ?? "";
        Database = target?.Database ?? "";
        Port = target?.Port ?? 0;
        Username = target?.UserID ?? "";
        var ids = GlobalAutomation
            || !ControlledEnabled ? [] : configuration?.GetSection($"{Section}:SeasonIds").Get<int[]>() ?? [];
        if (mode == "ControlledManualSandbox")
        {
            if (environment?.EnvironmentName != Environments.Development
                || ids.Length == 0
                || ids.Any(i => i <= 0)
                || ids
                .Distinct()
                .Count() != ids.Length)
            {
                throw new InvalidOperationException("Manual finalization requires Development and explicit owned Season scope.");
            }
            ManualSportId = configuration!.GetValue<int?>($"{Section}:SportId");
            if (ManualSportId is null or <= 0)
            {
                throw new InvalidOperationException("Manual finalization requires explicit Sport scope.");
            }
        }
        else if (mode == LocalDevelopmentMode)
        {
            RequireDevelopmentConnection(configuration!, environment);
        }
        else if (mode == ProductionMode)
        {
            if (environment?.IsProduction() != true)
            {
                throw new InvalidOperationException("Production finalization requires the Production environment.");
            }
        }
        else if (ControlledEnabled)
        {
            RequireControlledTarget(configuration!, environment, ids);
        }
        SeasonIds = ids.ToHashSet();
    }

    public bool Allows(int seasonId, int? sportId = null) => ControlledEnabled && seasonId > 0 &&
        (GlobalAutomation || SeasonIds.Contains(seasonId) &&
            (sportId is null || ManualSportId is null || ManualSportId == sportId));

    public static void RequireControlledTarget(
        IConfiguration configuration,
        IHostEnvironment? environment,
        IReadOnlyCollection<int> ids)
    {
        if (ids.Count == 0 || ids.Any(id => id <= 0) || ids.Distinct().Count() != ids.Count)
        {
            throw new InvalidOperationException("Controlled activation requires Development and explicit unique owned Season IDs.");
        }
        RequireDevelopmentConnection(configuration, environment);
    }

    public static void RequireDevelopmentConnection(
        IConfiguration configuration,
        IHostEnvironment? environment)
    {
        if (environment?.EnvironmentName != Environments.Development)
        {
            throw new InvalidOperationException("Controlled activation requires Development.");
        }
        _ = DatabaseConfiguration.ParseMySqlTarget(configuration.GetConnectionString("DefaultConnection"));
    }

    public static void ValidateStartup(IConfiguration configuration, IHostEnvironment environment)
    {
        var runtime = new RankSeasonRuntimePolicy(configuration, environment);
        if (configuration.GetValue<bool>("RankSeasons:LifecycleScheduler:Enabled"))
        {
            if (runtime.Mode == "ControlledManualSandbox")
            {
                throw new InvalidOperationException("Manual finalization and the lifecycle scheduler cannot be enabled together.");
            }
            if (runtime.Mode == ControlledE2EMode)
            {
                RequireControlledTarget(configuration, environment,
                    configuration.GetSection("RankSeasons:LifecycleScheduler:SeasonIds").Get<int[]>() ?? []);
            }
        }
    }
}

public sealed class ControlledSeasonCompletionGate(AppDbContext context, RankSeasonRuntimePolicy policy,
    MatchEvidenceCompletionGate candidate) : ISeasonMatchCompletionGate
{
    internal bool AllowsScheduler => policy.GlobalAutomation;
    public bool Allows(int seasonId) => policy.Allows(seasonId);
    public bool Allows(int seasonId, int sportId) => policy.Allows(seasonId, sportId);
    public async Task ValidateEffectiveTargetAsync(CancellationToken token)
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Database target validation requires a transaction.");
        }
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.Transaction = context.Database.CurrentTransaction.GetDbTransaction();
        command.CommandText = "SELECT DATABASE(), CURRENT_USER(), @@port";
        await using var reader = await command.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token) || reader.GetString(0) != policy.Database
            || !DatabaseConfiguration.MatchesConfiguredUsername(reader.GetString(1), policy.Username)
            || Convert.ToUInt32(reader.GetValue(2)) != policy.Port)
        {
            throw new InvalidOperationException("Rank Season runtime refused effective database/principal.");
        }
    }
    public async Task<bool> IsCompleteAsync(
        SeasonMatchCompletionRequest request,
        CancellationToken token = default)
    {
        if (!Allows(request.SeasonId, request.SportId))
        {
            return false;
        }
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Controlled gate requires engine transaction.");
        }
        await ValidateEffectiveTargetAsync(token);
        return await candidate.IsCompleteAsync(request, token);
    }
}
