using System.Data;
using System.Data.Common;
using System.Runtime.ExceptionServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using MySql.Data.MySqlClient;
using SportHub.API.Data;

namespace SportHub.API.Services;

public class SupportTransactionUnavailableException(Exception cause)
    : Exception("Support transaction unavailable.", cause);
public sealed class SupportCommitOutcomeUnknownException(Exception cause)
    : SupportTransactionUnavailableException(cause);

// Infrastructure only. Callers must reauthorize/reload inside every attempt; never perform
// external side effects in work. No InMemory atomicity emulation or implicit transaction nesting.
// Callbacks must not replace connections, change provider/session state, retain entities across
// attempts, or mutate context configuration. A contaminated operation scope must be discarded.
public sealed class SupportTransaction(AppDbContext db)
{
    private int running;
    private bool unsafeScope;

    public async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(work);
        if (Interlocked.CompareExchange(ref running, 1, 0) != 0)
        {
            throw new InvalidOperationException("A Support operation is already running.");
        }
        try
        {
            if (unsafeScope)
            {
                throw new SupportTransactionUnavailableException(
                                new InvalidOperationException("Discard the unsafe Support operation scope."));
            }
            if (!db.Database.IsRelational())
            {
                throw new NotSupportedException("Support transactions require a relational provider.");
            }            // HasChanges alone can miss scalar edits when automatic detection is disabled.
            // Detect before rejecting an unexpected/dirty context; never Clear caller state here.
            db.ChangeTracker.DetectChanges();
            RequireBaselineSettings();
            if (db.Database.CurrentTransaction is not null || db.ChangeTracker.HasChanges())
            {
                throw new InvalidOperationException("Support requires a clean, independent unit of work.");
            }
            var connection = db.Database.GetDbConnection();

            for (var attempt = 1; ; attempt++)
            {
                token.ThrowIfCancellationRequested();
                RequireBaselineSettings();
                RequireConnection(connection);
                if (db.Database.CurrentTransaction is not null)
                {
                    throw new InvalidOperationException("The previous Support transaction was not released.");
                }
                db.ChangeTracker.Clear();
                IDbContextTransaction? transaction = null;
                var commitStarted = false;
                var rollbackConfirmed = false;
                Exception? failure = null;
                T result = default!;
                try
                {
                    transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
                    result = await work(token);
                    if (!ReferenceEquals(db.Database.CurrentTransaction, transaction))
                    {
                        throw new InvalidOperationException("Support work must not end or replace its transaction.");
                    }
                    RequireBaselineSettings();
                    RequireConnection(connection);
                    // Ensure the complete aggregate is detected, not only staged child records.
                    db.ChangeTracker.DetectChanges();
                    RequireBaselineSettings();
                    await db.SaveChangesAsync(token);
                    RequireBaselineSettings();
                    RequireConnection(connection);
                    if (!ReferenceEquals(db.Database.CurrentTransaction, transaction))
                    {
                        throw new InvalidOperationException("Support save must preserve its transaction.");
                    }
                    commitStarted = true;
                    await transaction.CommitAsync(token);
                }
                catch (Exception ex)
                {
                    failure = ex;
                    if (transaction is not null)
                    {
                        try
                        {
                            await transaction.RollbackAsync(CancellationToken.None);
                            rollbackConfirmed = true;
                        }
                        catch (Exception rollback)
                        {
                            unsafeScope = true;
                            failure = new SupportTransactionUnavailableException(new AggregateException(ex, rollback));
                        }
                    }
                    // Even a 1213/1205 reported by Commit is not proof that replay is safe.
                    if (commitStarted)
                    {
                        unsafeScope = true;
                        failure = new SupportCommitOutcomeUnknownException(failure);
                    }
                }
                finally
                {
                    if (transaction is not null)
                    {
                        try
                        {
                            await transaction.DisposeAsync();
                        }
                        catch (Exception disposal)
                        {
                            unsafeScope = true;
                            failure = commitStarted ? new SupportCommitOutcomeUnknownException(disposal)
                                : new SupportTransactionUnavailableException(disposal);
                        }
                    }                    // Clear detaches entries, not mutable configuration. Validate AFTER cleanup
                    // as well: neither an unsafe callback nor cleanup hook may authorize a retry.
                    try
                    {
                        RequireBaselineSettings();
                        RequireConnection(connection);
                        if (db.Database.CurrentTransaction is not null)
                        {
                            throw new InvalidOperationException("Support cleanup did not release its transaction.");
                        }
                    }
                    catch (Exception invariant)
                    {
                        unsafeScope = true;
                        var cause = failure is null ? invariant : new AggregateException(failure, invariant);
                        failure = commitStarted ? new SupportCommitOutcomeUnknownException(cause)
                            : new SupportTransactionUnavailableException(cause);
                    }
                    db.ChangeTracker.Clear();
                }

                if (failure is null)
                {
                    return result;
                }
                if (!commitStarted && rollbackConfirmed && Retryable(failure))
                {
                    if (attempt >= 3)
                    {
                        throw new SupportTransactionUnavailableException(failure);
                    }
                    await Task.Delay(TimeSpan.FromMilliseconds(20 * attempt), token);
                    continue;
                }
                ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }
        finally
        {
            Volatile.Write(ref running, 0);
        }
    }

    // Approved Program/EF defaults, not a snapshot accepting arbitrary entry settings.
    // Do not normalize these silently: rejection preserves evidence of unsafe caller state.
    private void RequireBaselineSettings()
    {
        var tracker = db.ChangeTracker;
        if (!tracker.AutoDetectChangesEnabled || tracker.QueryTrackingBehavior != QueryTrackingBehavior.TrackAll ||
            !tracker.LazyLoadingEnabled || tracker.CascadeDeleteTiming != CascadeTiming.Immediate ||
            tracker.DeleteOrphansTiming != CascadeTiming.Immediate ||
            db.Database.AutoTransactionBehavior != AutoTransactionBehavior.WhenNeeded ||
            !db.Database.AutoSavepointsEnabled || db.Database.GetCommandTimeout() is not null ||
            System.Transactions.Transaction.Current is not null
            ||
            db.GetService<IDbContextTransactionManager>() is ITransactionEnlistmentManager { EnlistedTransaction: not null })
        {
            unsafeScope = true;
            throw new InvalidOperationException("Support context configuration is not at its approved baseline.");
        }
    }

    private void RequireConnection(DbConnection expected)
    {
        var current = db.Database.CurrentTransaction;
        if (!ReferenceEquals(db.Database.GetDbConnection(), expected) || expected.State == ConnectionState.Broken ||
            (current is not null && (expected.State != ConnectionState.Open ||
                !ReferenceEquals(current.GetDbTransaction().Connection, expected) ||
                current.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted)))
        {
            unsafeScope = true;
            throw new InvalidOperationException("Support connection state changed unexpectedly.");
        }
    }

    private static bool Retryable(Exception ex) => ex is MySqlException { Number: 1213 or 1205 }
        || (ex is DbUpdateException { InnerException: MySqlException { Number: 1213 or 1205 } }
            && ex is not DbUpdateConcurrencyException);
}
