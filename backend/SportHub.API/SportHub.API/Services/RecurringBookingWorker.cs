namespace SportHub.API.Services;

public sealed class RecurringBookingWorker(
    IServiceScopeFactory scopes,
    ILogger<RecurringBookingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var count = await scope.ServiceProvider.GetRequiredService<RecurringBookingService>().ExpireAsync(token);
                if (count > 0)
                {
                    logger.LogInformation("Expired {Count} recurring booking groups", count);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Recurring booking expiry failed");
            }
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(30), token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
