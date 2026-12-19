namespace SportHub.API.Services;

public sealed class PayOSReconciliationWorker(
    IServiceScopeFactory scopes,
    ILogger<PayOSReconciliationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var count = await scope.ServiceProvider.GetRequiredService<PayOSPaymentService>().ReconcilePendingAsync(token);
                if (count > 0)
                {
                    logger.LogInformation("Reconciled {Count} payOS payments", count);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "payOS reconciliation worker failed");
            }
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(8), token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
