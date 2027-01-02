using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Collection;

public sealed class BoardScheduler(BoardCatalog catalog, IEnumerable<IBoardCollector> collectors,
    IDbContextFactory<JobRadarDb> factory, TimeProvider clock, CollectionPlan? plan = null, LoadMonitor? load = null)
{
    private readonly Dictionary<Provider, IBoardCollector> adapters = collectors.ToDictionary(c => c.Provider);
    private readonly SemaphoreSlim gate = new(1, 1);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(6);
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<int> RunDueAsync(CancellationToken cancellation, string? manual = null)
    {
        if (adapters.Count == 0 || !await gate.WaitAsync(0, cancellation)) return 0;
        try
        {
            if (load?.High() == true || (plan != null &&
                !CollectionPlan.Defaults.Keys.Any(k => !CollectionPlan.IsMail(k) && plan[k].Enabled))) return 0;
            await using var db = await factory.CreateDbContextAsync(cancellation);
            if (catalog.RequireAreas && !await db.Preferences.AnyAsync(p => p.AreaWeightsJson != "{}", cancellation))
                return 0;
            var sources = await db.Sources.ToDictionaryAsync(s => s.SourceKey, cancellation);
            IEnumerable<Board> leads = adapters.ContainsKey(Provider.Greenhouse)
                ? await Discovery.FromAlerts(db, sources, cancellation) : [];
            var boards = catalog.Boards.Concat(leads).Distinct().Where(b => adapters.ContainsKey(b.Provider)
                && (plan == null || plan[CollectionPlan.Group(b)].Enabled)
                && (manual is null or "all" || manual == CollectionPlan.Group(b))).ToArray();
            var start = Now;
            var offset = 0;
            foreach (var board in boards)
            {
                if (sources.TryGetValue(board.Key, out var current))
                {
                    if (plan != null && current.Enabled && current.LastErrorCode == null &&
                        current.LastSuccessAt is DateTime last && current.LastAttemptAt <= last)
                        current.NextRunAt = last.AddMinutes(plan[CollectionPlan.Group(board)].Minutes);
                    continue;
                }
                var source = new Source
                {
                    SourceKey = board.Key, Kind = board.Provider.ToString(),
                    Enabled = true, NextRunAt = start.AddMinutes(offset++)
                };
                // A newly discovered board must also respect provider-wide backoff.
                var cooldown = sources.Values.Where(s => s.Kind == source.Kind &&
                    s.LastErrorCode == nameof(RunStatus.RateLimited)).Max(s => s.NextRunAt);
                if (cooldown > source.NextRunAt) source.NextRunAt = cooldown;
                db.Sources.Add(source);
                sources.Add(board.Key, source);
            }
            await db.SaveChangesAsync(cancellation);

            // Spread overdue work across ticks without starving other providers.
            var attempted = new HashSet<Provider>();
            foreach (var board in boards.OrderBy(b => sources[b.Key].NextRunAt).ThenBy(b => sources[b.Key].LastAttemptAt))
            {
                var source = sources[board.Key];
                if (load?.High() == true) break;
                if (!source.Enabled || attempted.Contains(board.Provider)) continue;
                var peers = sources.Values.Where(s => s.Kind == source.Kind);
                if (peers.Any(s => s.LastErrorCode == nameof(RunStatus.RateLimited) && s.NextRunAt > Now)) continue;
                if (plan != null && peers.Any(s => s.LastAttemptAt > Now.AddMinutes(-1))) continue;
                var early = manual != null && source.LastErrorCode == null && source.LastSuccessAt != null &&
                    source.LastAttemptAt <= Now.AddMinutes(-15);
                if (source.NextRunAt > Now && !early) continue;
                attempted.Add(board.Provider);
                await RunOneAsync(db, source, board, adapters[board.Provider], cancellation);
            }
            return attempted.Count;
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
        source.NextRunAt = Now.AddMinutes(15); // Reserve before I/O in case of interruption.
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
            var cadence = plan != null ? TimeSpan.FromMinutes(plan[CollectionPlan.Group(board)].Minutes)
                : board.IsCareerPage ? TimeSpan.FromHours(12) : Interval;
            source.NextRunAt = source.Enabled ? now + cadence : null;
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

internal sealed class CollectionWorker(CollectionCycle scheduler, ILogger<CollectionWorker> logger,
    TimeProvider clock) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await scheduler.Run(null, stoppingToken);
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
