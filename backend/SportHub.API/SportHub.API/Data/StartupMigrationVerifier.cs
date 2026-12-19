using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace SportHub.API.Data;

public static class StartupMigrationVerifier
{
    public static Task VerifyAsync(DatabaseFacade database, CancellationToken token = default) =>
        VerifyAsync(database.GetMigrations(),
            cancellationToken => database.GetAppliedMigrationsAsync(cancellationToken), token);

    public static async Task VerifyAsync(IEnumerable<string> compiledMigrations,
        Func<CancellationToken, Task<IEnumerable<string>>> readAppliedMigrations,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(compiledMigrations);
        ArgumentNullException.ThrowIfNull(readAppliedMigrations);

        var applied = await readAppliedMigrations(token);
        RequireExactChain(compiledMigrations, applied);
    }

    public static void RequireExactChain(
        IEnumerable<string> compiledMigrations,
        IEnumerable<string> appliedMigrations)
    {
        ArgumentNullException.ThrowIfNull(compiledMigrations);
        ArgumentNullException.ThrowIfNull(appliedMigrations);

        var compiled = compiledMigrations.ToArray();
        var applied = appliedMigrations.ToArray();
        var expectedIds = compiled.ToHashSet(StringComparer.Ordinal);
        var appliedIds = applied.ToHashSet(StringComparer.Ordinal);
        var pending = expectedIds.Except(appliedIds, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var unexpected = appliedIds.Except(expectedIds, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var problems = new List<string>();

        if (compiled.Length == 0)
        {
            problems.Add("the application contains no migrations");
        }
        if (compiled.Length != expectedIds.Count)
        {
            problems.Add("the application migration list contains duplicate IDs");
        }
        if (applied.Length != appliedIds.Count)
        {
            problems.Add("the database migration history contains duplicate IDs");
        }
        if (pending.Length > 0)
        {
            problems.Add($"pending migrations: {string.Join(", ", pending)}");
        }
        if (unexpected.Length > 0)
        {
            problems.Add($"unexpected history entries: {string.Join(", ", unexpected)}");
        }
        if (problems.Count > 0)
        {
            throw new InvalidOperationException(
                $"Database migration history does not match the application migration chain: {string.Join("; ", problems)}. No migrations were applied automatically.");
        }
    }
}
