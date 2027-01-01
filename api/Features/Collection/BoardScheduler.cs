using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Collection;

public sealed class BoardScheduler(BoardCatalog catalog, IEnumerable<IBoardCollector> collectors,
    IDbContextFactory<JobRadarDb> factory, TimeProvider clock)
{
    private readonly Dictionary<Provider, IBoardCollector> adapters = collectors.ToDictionary(c => c.Provider);
    private readonly SemaphoreSlim gate = new(1, 1);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(6);
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task RunDueAsync(CancellationToken cancellation)
    {
        if (adapters.Count == 0 || !await gate.WaitAsync(0, cancellation)) return;
        try
        {
            await using var db = await factory.CreateDbContextAsync(cancellation);
            var sources = await db.Sources.ToDictionaryAsync(s => s.SourceKey, cancellation);
            var boards = catalog.Boards.Distinct().Where(b => adapters.ContainsKey(b.Provider)).ToArray();
            var start = Now;
            var offset = 0;
            foreach (var board in boards)
            {
                if (sources.ContainsKey(board.Key)) continue;
                var source = new Source
                {
                    SourceKey = board.Key, Kind = board.Provider.ToString(),
                    Enabled = true, NextRunAt = start.AddMinutes(offset++)
                };
                db.Sources.Add(source);
                sources.Add(board.Key, source);
            }
            await db.SaveChangesAsync(cancellation);

            // Spread overdue work across ticks without starving other providers.
            var attempted = new HashSet<Provider>();
            foreach (var board in boards.OrderBy(b => sources[b.Key].NextRunAt).ThenBy(b => sources[b.Key].LastAttemptAt))
            {
                var source = sources[board.Key];
                if (!source.Enabled || source.NextRunAt > Now || !attempted.Add(board.Provider)) continue;
                await RunOneAsync(db, source, board, adapters[board.Provider], cancellation);
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task RunOneAsync(JobRadarDb db, Source source, Board board,
        IBoardCollector collector, CancellationToken cancellation)
    {
        source.LastAttemptAt = Now;
        await db.SaveChangesAsync(cancellation);
        CollectionResult result;
        try
        {
            result = await collector.CollectAsync(board, source.Cursor, cancellation);
        }
        catch (Exception) when (!cancellation.IsCancellationRequested)
        {
            result = new(RunStatus.Failed);
        }
        cancellation.ThrowIfCancellationRequested();

        var now = Now;
        if (result.Status == RunStatus.Complete)
        {
            // A successful initial probe without a match ends discovery for this seed.
            source.Enabled = source.LastSuccessAt.HasValue || result.HasEligibleOpening;
            source.LastSuccessAt = now;
            source.LastErrorCode = null;
            source.Cursor = result.Cursor;
            source.NextRunAt = source.Enabled ? now + Interval : null;
        }
        else
        {
            var delay = source.LastErrorCode is null ? TimeSpan.FromMinutes(15) : Interval;
            if (result.Status == RunStatus.BoardNotFound)
                delay = source.LastErrorCode == nameof(RunStatus.BoardNotFound)
                    ? TimeSpan.FromDays(7) : TimeSpan.FromDays(1);
            if (result.RetryAfter is TimeSpan retry && retry > delay) delay = retry;
            source.LastErrorCode = result.Status.ToString();
            source.NextRunAt = delay > DateTime.MaxValue - now ? DateTime.MaxValue : now + delay;
            if (result.Status == RunStatus.RateLimited)
            {
                foreach (var peer in db.Sources.Local.Where(s => s.Kind == source.Kind && s.Enabled))
                {
                    if (peer.NextRunAt is null || peer.NextRunAt < source.NextRunAt)
                        peer.NextRunAt = source.NextRunAt;
                }
            }
        }
        await db.SaveChangesAsync(cancellation);
    }
}

internal sealed class CollectionWorker(BoardScheduler scheduler, ILogger<CollectionWorker> logger,
    TimeProvider clock) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await scheduler.RunDueAsync(stoppingToken);
            }
            catch (Exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Board scheduling failed. Will retry on the next tick.");
            }
            // Measure from completion. A timer started before discovery can wake just
            // before the second seed is due and bunch two providers on the next tick.
            await Task.Delay(TimeSpan.FromMinutes(1), clock, stoppingToken);
        }
    }
}
