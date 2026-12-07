using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SportHub.API.Entities;

namespace SportHub.API.Data;

public sealed class SupportEventAppendOnlyInterceptor : SaveChangesInterceptor
{
    private static void Validate(DbContext? db)
    {
        if (db is null)
        {
            return;
        }        // Detect this type even with automatic detection disabled; do not force detection
        // on unrelated entities when another module intentionally disabled it.
        foreach (var entry in db.ChangeTracker.Entries<SupportConversationEvent>().ToList())
        {
            entry.DetectChanges();
            if (entry.State is EntityState.Modified or EntityState.Deleted)
            {
                throw new InvalidOperationException("Support conversation events are append-only.");
            }
        }
    }
    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        Validate(eventData.Context);
        return result;
    }
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Validate(eventData.Context);
        return ValueTask.FromResult(result);
    }
}
