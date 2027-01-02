using System.Threading.Channels;
using JobRadar.Api.Features.Scoring;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Feed;

public static class JobActions
{
    public record Discard(string? Reason);
    public record Undo(DateTime DiscardedAt);

    public static void MapJobActions(this WebApplication app)
    {
        app.MapPut("/api/jobs/{id:int}/submission", async Task<IResult> (
            int id, JobRadarDb db, TimeProvider clock, CancellationToken ct) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var application = await db.Applications.SingleOrDefaultAsync(a => a.JobId == id, ct);
            if (application?.SubmittedAt is DateTime recorded)
                return Results.Ok(new { submittedAt = recorded });
            if (!await db.Jobs.AnyAsync(j => j.Id == id && j.ClosedAt == null && j.DiscardedAt == null, ct))
                return Results.NotFound();

            var submittedAt = clock.GetUtcNow().UtcDateTime;
            if (application == null)
            {
                application = new Application { JobId = id };
                db.Applications.Add(application);
            }
            application.SubmittedAt = submittedAt;
            db.StageChanges.Add(new StageChange { JobId = id, Stage = Stage.Submitted, AtUtc = submittedAt });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(new { submittedAt });
        });

        app.MapPut("/api/jobs/{id:int}/save", async Task<IResult> (int id, JobRadarDb db, TimeProvider clock) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            if (!await db.Jobs.AnyAsync(j => j.Id == id && j.ClosedAt == null && j.DiscardedAt == null))
                return Results.NotFound();
            if (await db.Applications.AnyAsync(a => a.JobId == id))
            {
                var last = await db.StageChanges.Where(s => s.JobId == id).OrderByDescending(s => s.Id)
                    .Select(s => (Stage?)s.Stage).FirstOrDefaultAsync();
                return last == Stage.Saved && !await db.Applications.AnyAsync(a => a.JobId == id && a.SubmittedAt != null)
                    ? Results.NoContent() : Results.Conflict();
            }
            db.Applications.Add(new Application { JobId = id });
            db.StageChanges.Add(new StageChange { JobId = id, Stage = Stage.Saved, AtUtc = clock.GetUtcNow().UtcDateTime });
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.NoContent();
        });

        app.MapPost("/api/jobs/{id:int}/discard", async Task<IResult> (int id, Discard input,
            JobRadarDb db, TimeProvider clock, DiscardQueue queue) =>
        {
            var reason = input.Reason?.Trim();
            if (reason is not (null or "" or "Salário baixo" or "Localização" or "Requisitos técnicos" or
                "Pouco interesse" or "Outro")) return Results.BadRequest();
            await using var tx = await db.Database.BeginTransactionAsync();
            var job = await db.Jobs.SingleOrDefaultAsync(j => j.Id == id && j.ClosedAt == null && j.DiscardedAt == null);
            if (job == null) return Results.NotFound();
            var now = clock.GetUtcNow().UtcDateTime;
            job.DiscardedAt = now;
            job.DiscardReason = string.IsNullOrEmpty(reason) ? null : reason;
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            queue.Schedule(id, now);
            return Results.Ok(new { job.Id, job.Title, job.DiscardedAt, expiresAt = now + JobStore.UndoWindow });
        });

        app.MapGet("/api/discards/pending", async (JobRadarDb db, TimeProvider clock) =>
        {
            var cutoff = clock.GetUtcNow().UtcDateTime - JobStore.UndoWindow;
            return await db.Jobs.Where(j => j.DiscardedAt > cutoff).OrderBy(j => j.DiscardedAt)
                .Select(j => new { j.Id, j.Title, j.DiscardedAt, expiresAt = j.DiscardedAt + JobStore.UndoWindow })
                .ToListAsync();
        });

        app.MapPost("/api/jobs/{id:int}/undo", async Task<IResult> (int id, Undo input, JobRadarDb db, TimeProvider clock) =>
        {
            if (input.DiscardedAt.Kind != DateTimeKind.Utc) return Results.BadRequest();
            await using var tx = await db.Database.BeginTransactionAsync();
            var job = await db.Jobs.SingleOrDefaultAsync(j => j.Id == id);
            var now = clock.GetUtcNow().UtcDateTime;
            if (job == null || job.DiscardedAt != input.DiscardedAt || input.DiscardedAt <= now - JobStore.UndoWindow)
                return Results.Conflict();
            job.DiscardedAt = null;
            job.DiscardReason = null;
            if (job.ClosedAt == null && await ScoreCache.Current(db) is { } profile)
                ScoreCache.Apply(job, profile, now);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.NoContent();
        });
    }
}

// The database is authoritative across restarts. Old timers cannot clear a restored or newer discard.
public sealed class DiscardQueue(IDbContextFactory<JobRadarDb> factory, TimeProvider clock,
    ILogger<DiscardQueue> logger) : BackgroundService
{
    private readonly Channel<(int Id, DateTime Due)> pending = Channel.CreateUnbounded<(int, DateTime)>();

    public void Schedule(int id, DateTime at) => pending.Writer.TryWrite((id, at + JobStore.UndoWindow));

    public async Task Restore(JobRadarDb db)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        var now = clock.GetUtcNow().UtcDateTime;
        await JobStore.ClearDiscarded(db, now);
        var cutoff = now - JobStore.UndoWindow;
        foreach (var row in await db.Jobs.Where(j => j.DiscardedAt > cutoff).Select(j => new { j.Id, j.DiscardedAt })
            .OrderBy(j => j.DiscardedAt).ToListAsync())
            Schedule(row.Id, row.DiscardedAt!.Value);
        await tx.CommitAsync();
    }

    protected override async Task ExecuteAsync(CancellationToken token)
    {
        await foreach (var (id, due) in pending.Reader.ReadAllAsync(token))
        {
            while (!token.IsCancellationRequested)
            {
                var delay = due - clock.GetUtcNow().UtcDateTime;
                if (delay > TimeSpan.Zero)
                {
                    await Task.Delay(delay < TimeSpan.FromMilliseconds(1) ? TimeSpan.FromMilliseconds(1) : delay, clock, token);
                    continue;
                }
                try
                {
                    await using var db = await factory.CreateDbContextAsync(token);
                    await using var tx = await db.Database.BeginTransactionAsync(token);
                    await JobStore.ClearDiscarded(db, clock.GetUtcNow().UtcDateTime, id);
                    await tx.CommitAsync(token);
                    break;
                }
                catch (Microsoft.Data.Sqlite.SqliteException)
                {
                    logger.LogWarning("Discard cleanup deferred.");
                    await Task.Delay(TimeSpan.FromSeconds(2), clock, token);
                }
            }
        }
    }
}
