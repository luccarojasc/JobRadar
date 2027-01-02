using JobRadar.Api.Features.Outlook;

namespace JobRadar.Api.Features.Alerts;

public sealed class AlertWorker(OutlookSession session, TimeProvider clock, ILogger<AlertWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var response = await session.Run("alerts", null, stoppingToken);
            if (response is IStatusCodeHttpResult { StatusCode: 429 or 502 })
                logger.LogWarning("Alert import deferred until the next scheduled check.");
            await Task.Delay(TimeSpan.FromMinutes(30), clock, stoppingToken);
        }
    }
}
