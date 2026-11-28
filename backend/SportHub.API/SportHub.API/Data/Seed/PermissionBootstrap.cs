namespace SportHub.API.Data.Seed;

// Environment-independent startup orchestration. The caller owns its existing scope/transaction.
public static class PermissionBootstrap
{
    public static async Task RunAsync(Func<Task> initialize, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(initialize);
        ArgumentNullException.ThrowIfNull(logger);
        try { await initialize(); }
        catch (Exception failure)
        {
            // No provider message, SQL, configuration, account data or credentials in diagnostics.
            try { logger.LogError("Permission bootstrap failed ({ExceptionType}). Startup stopped.", failure.GetType().FullName); }
            catch { /* A failing diagnostic sink must not replace the original bootstrap failure. */ }
            throw;
        }
    }
}
