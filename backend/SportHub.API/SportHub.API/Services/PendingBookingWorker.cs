namespace SportHub.API.Services;

public sealed class PendingBookingWorker(
    IServiceScopeFactory scopes,
    BookingHoldOptions options,
    ILogger<PendingBookingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var expired = await scope.ServiceProvider.GetRequiredService<PendingBookingService>().SweepAsync(stoppingToken);
                if (expired > 0)
                {
                    logger.LogInformation("Expired {Count} pending bookings", expired);
                }
                if (expired == 100)
                {
                    continue;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Pending booking sweep failed; will retry from stored deadlines");
            }
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(options.SweepSeconds), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
