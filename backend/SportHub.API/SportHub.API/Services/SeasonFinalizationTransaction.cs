using Microsoft.EntityFrameworkCore.Storage;
using SportHub.API.DTOs.Rank;

namespace SportHub.API.Services;

// Both legacy Finalize and atomic Close+Finalize use this single commit boundary.
// A known non-success or exception rolls back; an ambiguous commit is never retried here.
public static class SeasonFinalizationTransaction
{
    public static async Task<SeasonFinalizeResult> RunAsync(IDbContextTransaction transaction,
        Func<Task<SeasonFinalizeResult>> operation, Action clearTracking, CancellationToken token)
    {
        try
        {
            var result = await operation();
            if (result.Outcome == SeasonFinalizeOutcome.Finalized)
            {
                await transaction.CommitAsync(token);
            }
            else
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }
            return result;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
        finally
        {
            clearTracking();
        }
    }
}
