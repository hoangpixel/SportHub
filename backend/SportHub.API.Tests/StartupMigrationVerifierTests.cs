using SportHub.API.Data;
using Xunit;

namespace SportHub.API.Tests;

public sealed class StartupMigrationVerifierTests
{
    [Fact]
    public async Task StartupChecksMigrationsAndSkipsDemoBootstrapWhenAutoBootstrapIsDisabled()
    {
        var events = new List<string>();
        var appliedReads = 0;

        await StartupDatabaseInitializer.InitializeAsync(
            autoFreshDemoAccounts: false,
            verifyMigrations: _ => StartupMigrationVerifier.VerifyAsync(
                ["20260101000000_Initial", "20260102000000_Next"],
                _ =>
                {
                    appliedReads++;
                    return Task.FromResult<IEnumerable<string>>(["20260101000000_Initial", "20260102000000_Next"]);
                }),
            initializeFreshDemoAccounts: _ =>
            {
                events.Add("demo");
                return Task.CompletedTask;
            },
            initializeNormalStartup: _ =>
            {
                events.Add("normal");
                return Task.CompletedTask;
            });

        Assert.Equal(1, appliedReads);
        Assert.Equal(["normal"], events);
    }

    [Fact]
    public async Task PendingAndUnexpectedMigrationsFailBeforeAnyStartupInitialization()
    {
        var appliedReads = 0;
        var initializationCalls = 0;

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            StartupDatabaseInitializer.InitializeAsync(
                autoFreshDemoAccounts: false,
                verifyMigrations: _ => StartupMigrationVerifier.VerifyAsync(
                    ["20260101000000_Initial", "20260102000000_Next"],
                    _ =>
                    {
                        appliedReads++;
                        return Task.FromResult<IEnumerable<string>>(["20260101000000_Initial", "legacy_migration"]);
                    }),
                initializeFreshDemoAccounts: _ =>
                {
                    initializationCalls++;
                    return Task.CompletedTask;
                },
                initializeNormalStartup: _ =>
                {
                    initializationCalls++;
                    return Task.CompletedTask;
                }));

        Assert.Equal(1, appliedReads);
        Assert.Equal(0, initializationCalls);
        Assert.Contains("pending migrations: 20260102000000_Next", exception.Message);
        Assert.Contains("unexpected history entries: legacy_migration", exception.Message);
        Assert.Contains("No migrations were applied automatically", exception.Message);
    }

    [Fact]
    public void ExactMigrationChainIsAcceptedAndEmptyOrDuplicateChainsAreRejected()
    {
        StartupMigrationVerifier.RequireExactChain(["a", "b"], ["b", "a"]);
        Assert.Throws<InvalidOperationException>(() => StartupMigrationVerifier.RequireExactChain([], []));
        Assert.Throws<InvalidOperationException>(() => StartupMigrationVerifier.RequireExactChain(["a", "a"], ["a"]));
        Assert.Throws<InvalidOperationException>(() => StartupMigrationVerifier.RequireExactChain(["a"], ["a", "a"]));
    }

    [Fact]
    public async Task MigrationVerificationUsesOnlyTheReadHistoryCallback()
    {
        var history = new[] { "a", "b" };
        var before = history.ToArray();
        var readCount = 0;

        await StartupMigrationVerifier.VerifyAsync(["a", "b"], _ =>
        {
            readCount++;
            return Task.FromResult<IEnumerable<string>>(history);
        });

        Assert.Equal(1, readCount);
        Assert.Equal(before, history);
    }
}
