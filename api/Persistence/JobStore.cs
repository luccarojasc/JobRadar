using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Persistence;

// Each operation uses its own context so bulk updates cannot leave stale tracked rows.
public sealed class JobStore(IDbContextFactory<JobRadarDb> factory)
{
    public async Task TrackAsync(int jobId, DateTime now)
    {
        await using var db = await factory.CreateDbContextAsync();
        db.Applications.Add(new Application { JobId = jobId });
        db.StageChanges.Add(new StageChange { JobId = jobId, Stage = Stage.Saved, AtUtc = now });
        await db.SaveChangesAsync();
    }

    public async Task<DateTime> ConfirmAsync(int jobId, DateTime now)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var application = await db.Applications.SingleAsync(a => a.JobId == jobId);
        if (application.SubmittedAt is DateTime original)
            return original;

        application.SubmittedAt = now;
        db.StageChanges.Add(new StageChange { JobId = jobId, Stage = Stage.Submitted, AtUtc = now });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return now;
    }

    public async Task CleanAsync(DateTime now)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var discardCutoff = now - UndoWindow;
        await ClearDiscarded(db, now);

        var cutoff = now.AddDays(-30);
        var expired = await db.Jobs.Where(j => j.ClosedAt <= cutoff &&
            (j.DiscardedAt == null || j.DiscardedAt <= discardCutoff) &&
            !db.Listings.Any(l => l.JobId == j.Id && l.ClosedAt == null) &&
            !db.Applications.Any(a => a.JobId == j.Id && a.SubmittedAt != null))
            .Select(j => new { j.Id, j.PreviousJobId }).ToDictionaryAsync(j => j.Id, j => j.PreviousJobId);

        // Bypass the entire expired segment before deleting any of its members.
        foreach (var (id, previous) in expired)
        {
            var retained = previous;
            while (retained is int parent && expired.TryGetValue(parent, out var next))
                retained = next;
            await db.Jobs.Where(j => j.PreviousJobId == id)
                .ExecuteUpdateAsync(set => set.SetProperty(j => j.PreviousJobId, retained));
        }
        if (expired.Count > 0)
        {
            var ids = expired.Keys.ToArray();
            await db.Jobs.Where(j => ids.Contains(j.Id)).ExecuteDeleteAsync();
        }
        await transaction.CommitAsync();
    }

    public static readonly TimeSpan UndoWindow = TimeSpan.FromSeconds(10);

    public static async Task ClearDiscarded(JobRadarDb db, DateTime now, int? id = null)
    {
        var discardCutoff = now - UndoWindow;
        var discarded = db.Jobs.Where(j => j.DiscardedAt <= discardCutoff);
        if (id.HasValue) discarded = discarded.Where(j => j.Id == id.Value);
        await db.Listings.Where(l => l.OriginalUrl != null && discarded.Any(j => j.Id == l.JobId))
            .ExecuteUpdateAsync(set => set.SetProperty(l => l.OriginalUrl, (string?)null));
        await discarded
            .ExecuteUpdateAsync(set => set
                .SetProperty(j => j.Area, (string?)null)
                .SetProperty(j => j.Seniority, (string?)null)
                .SetProperty(j => j.Location, (string?)null)
                .SetProperty(j => j.WorkMode, (string?)null)
                .SetProperty(j => j.Contract, (string?)null)
                .SetProperty(j => j.WorkLanguage, (string?)null)
                .SetProperty(j => j.Currency, (string?)null)
                .SetProperty(j => j.PayPeriod, (string?)null)
                .SetProperty(j => j.BrazilEligible, (bool?)null)
                .SetProperty(j => j.SalaryMinMinor, (long?)null)
                .SetProperty(j => j.SalaryMaxMinor, (long?)null)
                .SetProperty(j => j.GrossMonthlyBrlMinCents, (long?)null)
                .SetProperty(j => j.GrossMonthlyBrlMaxCents, (long?)null)
                .SetProperty(j => j.Description, (string?)null)
                .SetProperty(j => j.RequirementsJson, (string?)null)
                .SetProperty(j => j.ApplyUrl, (string?)null)
                .SetProperty(j => j.BreakdownJson, (string?)null)
                .SetProperty(j => j.OverallScore, (decimal?)null)
                .SetProperty(j => j.TechnicalPercent, (decimal?)null)
                .SetProperty(j => j.ScoringVersion, (string?)null)
                .SetProperty(j => j.ScoredAt, (DateTime?)null));
    }
}
