namespace SportHub.API.Data;

public static class StartupDatabaseInitializer
{
    public static async Task InitializeAsync(
        bool autoFreshDemoAccounts,
        Func<CancellationToken, Task> verifyMigrations,
        Func<CancellationToken, Task> initializeFreshDemoAccounts,
        Func<CancellationToken, Task> initializeNormalStartup,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(verifyMigrations);
        ArgumentNullException.ThrowIfNull(initializeFreshDemoAccounts);
        ArgumentNullException.ThrowIfNull(initializeNormalStartup);

        await verifyMigrations(token);
        if (autoFreshDemoAccounts)
        {
            await initializeFreshDemoAccounts(token);
        }
        else
        {
            await initializeNormalStartup(token);
        }
    }
}
