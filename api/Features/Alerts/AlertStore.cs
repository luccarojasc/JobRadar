using JobRadar.Api.Features.Scoring;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Alerts;

public sealed class AlertStore(IDbContextFactory<JobRadarDb> factory, TimeProvider clock)
{
    // Alerts are incremental observations. Missing links never retire previous listings.
    public async Task<int> Import(IEnumerable<Opening> items, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var profile = await ScoreCache.Current(db);
        var now = clock.GetUtcNow().UtcDateTime;
        var added = 0;
        foreach (var group in items.DistinctBy(x => (x.Source, x.Key)).GroupBy(x => x.Source))
        {
            var key = "Alert:" + group.Key;
            var source = await db.Sources.SingleOrDefaultAsync(s => s.SourceKey == key, ct);
            if (source == null)
            {
                source = new Source { SourceKey = key, Kind = "MailAlert", Enabled = true };
                db.Sources.Add(source);
                await db.SaveChangesAsync(ct);
            }
            source.LastSuccessAt = now;
            foreach (var item in group)
            {
                var existing = await db.Listings.Where(l => l.SourceId == source.Id && l.ExternalKey == item.Key)
                    .OrderByDescending(l => l.Id).FirstOrDefaultAsync(ct);
                if (existing != null)
                {
                    if (existing.ClosedAt == null) existing.LastSeenAt = now;
                    continue;
                }
                var name = item.Company ?? "Empresa não informada";
                var company = item.Company == null ? null : await db.Companies.FirstOrDefaultAsync(c => c.Name == name, ct);
                if (company == null)
                {
                    company = new Company { Name = name };
                    db.Companies.Add(company);
                    await db.SaveChangesAsync(ct);
                }
                var job = new Job
                {
                    CompanyId = company.Id, Title = item.Title, Location = item.Location,
                    ApplyUrl = item.Url, FirstSeenAt = now
                };
                if (profile != null) ScoreCache.Apply(job, profile, now);
                db.Jobs.Add(job);
                await db.SaveChangesAsync(ct);
                db.Listings.Add(new Listing
                {
                    JobId = job.Id, SourceId = source.Id, ExternalKey = item.Key, OriginalUrl = item.Url,
                    FirstSeenAt = now, LastSeenAt = now
                });
                added++;
            }
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return added;
    }
}
