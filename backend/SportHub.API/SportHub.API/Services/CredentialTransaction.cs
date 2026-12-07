using System.Data;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.API.Entities;

namespace SportHub.API.Services;

public static class CredentialTransaction
{
    // Only the EF InMemory test provider needs a process gate; production correctness uses DB locks.
    private static readonly SemaphoreSlim OfflineGate = new(1, 1);
    public static async Task<T> RunAsync<T>(AppDbContext db, Func<Task<T>> work)
    {
        if (db.Database.CurrentTransaction is not null || db.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException("Credential operation requires a clean unit of work.");
        }
        var offline = db.Database.ProviderName == "Microsoft.EntityFrameworkCore.InMemory";
        if (offline)
        {
            await OfflineGate.WaitAsync();
        }
        try
        {
            for (var attempt = 0; ; attempt++)
            {
                db.ChangeTracker.Clear();
                await using var tx = offline ? null : await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                try
                {
                    var result = await work();
                    await db.SaveChangesAsync();
                    if (tx is not null)
                    {
                        await tx.CommitAsync();
                    }
                    return result;
                }
                catch (Exception ex) when (Retryable(ex))
                {
                    if (tx is not null)
                    {
                        await tx.RollbackAsync();
                    }
                    if (attempt >= 2)
                    {
                        throw new PasswordResetFault(503);
                    }
                }
                finally
                {
                    db.ChangeTracker.Clear();
                }
            }
        }
        finally
        {
            if (offline)
            {
                OfflineGate.Release();
            }
        }
    }
    private static bool Retryable(Exception ex) => ex is MySqlException { Number: 1062 or 1213 or 1205 }
        || ex is DbUpdateException { InnerException: MySqlException { Number: 1062 or 1213 or 1205 } };
    public static async Task<User?> LockUserAsync(AppDbContext db, int id)
    {
        // Clear identity map at the transaction boundary, before reading fresh state under the lock.
        var user = db.Database.IsRelational()
            ? await db.Users
                .FromSqlInterpolated($"SELECT * FROM `Users` WHERE `Id`={id} FOR UPDATE")
                .SingleOrDefaultAsync()
            : await db.Users.SingleOrDefaultAsync(u => u.Id == id);
        if (user is not null)
        {
            await db.Entry(user).Collection(u => u.AuthProviders).LoadAsync();
        }
        return user;
    }
}
