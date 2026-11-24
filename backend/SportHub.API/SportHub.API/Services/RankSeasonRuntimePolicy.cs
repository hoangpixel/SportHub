using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

// Deployment policy, independent of candidate evidence and authorization.
public sealed class RankSeasonRuntimePolicy
{
    public const string Section = "RankSeasons:Finalization";
    public const string LocalDevelopmentMode = "LocalDevelopment";
    public bool ControlledEnabled { get; }
    public string Mode { get; }
    public string Database { get; }
    public int? ManualSportId { get; }
    public IReadOnlySet<int> SeasonIds { get; }

    public RankSeasonRuntimePolicy(IConfiguration? configuration, IHostEnvironment? environment)
    {
        var mode = configuration?[$"{Section}:Mode"] ?? "Disabled";
        Mode = mode;
        Database = mode switch
        {
            "ControlledManualSandbox" => "sporthub_manual_test",
            LocalDevelopmentMode => "sporthub_dotnet",
            _ => "sporthub_rs_e2e_phase143b"
        };
        if (mode is not ("Disabled" or "ControlledE2E" or "ControlledManualSandbox" or LocalDevelopmentMode))
            throw new InvalidOperationException("Invalid Rank Seasons finalization mode.");
        ControlledEnabled = mode != "Disabled";
        var ids = configuration?.GetSection($"{Section}:SeasonIds").Get<int[]>() ?? [];
        if (mode == "ControlledManualSandbox")
        {
            if (environment?.EnvironmentName != "Development" || ids.Length == 0 || ids.Any(i => i <= 0) || ids.Distinct().Count() != ids.Length ||
                configuration?[$"{Section}:OwnerApproval"] != "FINALIZE_MANUAL_SANDBOX_V1" ||
                string.IsNullOrWhiteSpace(configuration?[$"{Section}:ApprovalReference"]))
                throw new InvalidOperationException("Manual finalization requires explicit owner approval and owned Season scope.");
            var target = new MySqlConnectionStringBuilder(configuration.GetConnectionString("DefaultConnection"));
            if (target.Server != "localhost" || target.Port != 3306 || target.Database != Database || target.UserID != "sporthub_manual_demo")
                throw new InvalidOperationException("Manual finalization requires exact local sandbox and non-root runtime principal.");
            ManualSportId = configuration.GetValue<int?>($"{Section}:SportId");
            if (ManualSportId is null or <= 0) throw new InvalidOperationException("Manual finalization requires explicit Sport scope.");
        }
        else if (mode == LocalDevelopmentMode)
        {
            var localConfig = configuration!;
            var target = new MySqlConnectionStringBuilder(localConfig.GetConnectionString("DefaultConnection"));
            if (environment?.EnvironmentName != Environments.Development ||
                target.Database != Database || !IsLoopback(target.Server))
                throw new InvalidOperationException("Local finalization requires Development and local sporthub_dotnet.");
        }
        else if (ControlledEnabled) RequireIsolatedTarget(configuration!, environment, ids);
        SeasonIds = ids.ToHashSet();
    }

    public bool Allows(int seasonId, int? sportId = null) => ControlledEnabled && seasonId > 0 &&
        (Mode == LocalDevelopmentMode || SeasonIds.Contains(seasonId) &&
            (sportId is null || ManualSportId is null || ManualSportId == sportId));

    public static void RequireIsolatedTarget(IConfiguration configuration, IHostEnvironment? environment, IReadOnlyCollection<int> ids)
    {
        if (ids.Count == 0 || ids.Any(id => id <= 0) || ids.Distinct().Count() != ids.Count)
            throw new InvalidOperationException("Controlled activation requires Development and explicit unique owned Season IDs.");
        RequireIsolatedConnection(configuration,environment);
    }

    public static void RequireIsolatedConnection(IConfiguration configuration,IHostEnvironment? environment)
    {
        if(environment?.EnvironmentName!="Development")throw new InvalidOperationException("Controlled activation requires Development.");
        var target = new MySqlConnectionStringBuilder(configuration.GetConnectionString("DefaultConnection"));
        if (target.Database != "sporthub_rs_e2e_phase143b" || target.Port != 3306 ||
            !IsLoopback(target.Server))
            throw new InvalidOperationException("Controlled activation refused: exact isolated E2E database required.");
    }

    private static bool IsLoopback(string server) =>
        server.Equals("localhost", StringComparison.OrdinalIgnoreCase) || server is "127.0.0.1" or "::1";

    public static void ValidateStartup(IConfiguration configuration, IHostEnvironment environment)
    {
        _ = new RankSeasonRuntimePolicy(configuration, environment);
        if (configuration.GetValue<bool>("RankSeasons:LifecycleScheduler:Enabled"))
            RequireIsolatedTarget(configuration, environment,
                configuration.GetSection("RankSeasons:LifecycleScheduler:SeasonIds").Get<int[]>() ?? []);
    }
}

public sealed class ControlledSeasonCompletionGate(AppDbContext context, RankSeasonRuntimePolicy policy,
    MatchEvidenceCompletionGate candidate) : ISeasonMatchCompletionGate
{
    public bool Allows(int seasonId) => policy.Allows(seasonId);
    public bool Allows(int seasonId, int sportId) => policy.Allows(seasonId, sportId);
    public async Task ValidateEffectiveTargetAsync(CancellationToken token)
    {
        if (context.Database.CurrentTransaction is null) throw new InvalidOperationException("Controlled gate requires engine transaction.");
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.Transaction = context.Database.CurrentTransaction.GetDbTransaction();
        command.CommandText = "SELECT DATABASE(), CURRENT_USER()";
        await using var reader = await command.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token) || reader.GetString(0) != policy.Database ||
            (policy.Mode == "ControlledManualSandbox" && reader.GetString(1) != "sporthub_manual_demo@localhost"))
            throw new InvalidOperationException("Controlled gate refused effective database/principal.");
    }
    public async Task<bool> IsCompleteAsync(SeasonMatchCompletionRequest request, CancellationToken token = default)
    {
        if (!Allows(request.SeasonId, request.SportId)) return false;
        if (context.Database.CurrentTransaction is null) throw new InvalidOperationException("Controlled gate requires engine transaction.");
        await ValidateEffectiveTargetAsync(token);
        return await candidate.IsCompleteAsync(request, token);
    }
}
