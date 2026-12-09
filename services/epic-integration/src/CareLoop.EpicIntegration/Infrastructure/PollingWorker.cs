using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CareLoop.EpicIntegration.Infrastructure;

/// <summary>
/// Re-syncs linked patients whose last sync is older than the polling interval, asking Epic only for changes
/// since each link's watermark. One patient failing never stops the others. Off in tests (Epic:Polling:Enabled).
/// </summary>
public sealed class PollingWorker(IServiceScopeFactory scopes, IOptions<EpicOptions> options, TimeProvider clock, ILogger<PollingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var polling = options.Value.Polling;
        if (!polling.Enabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(polling.Interval, clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await PollOnceAsync(polling.Interval, stoppingToken);
        }
    }

    public async Task PollOnceAsync(TimeSpan interval, CancellationToken cancellationToken)
    {
        var due = clock.GetUtcNow() - interval;
        List<Guid> patients;
        await using (var scope = scopes.CreateAsyncScope())
        {
            patients = await scope.ServiceProvider.GetRequiredService<EpicIntegrationDb>().EpicLinks
                .Where(l => l.LastSyncedAt == null || l.LastSyncedAt < due)
                .Select(l => l.PatientId)
                .ToListAsync(cancellationToken);
        }

        foreach (var patientId in patients)
        {
            await using var scope = scopes.CreateAsyncScope();
            try
            {
                await scope.ServiceProvider.GetRequiredService<EpicSync>().SyncIfChangedAsync(patientId, cancellationToken);
            }
            catch (Exception e) when (e is EpicUnavailableException or EpicUnauthorizedException or EpicReadException or SmartException)
            {
                // Already recorded on the link by EpicSync; the next tick tries again.
                logger.LogWarning("Polling sync skipped a patient: {Reason}", e.GetType().Name);
            }
        }
    }
}
