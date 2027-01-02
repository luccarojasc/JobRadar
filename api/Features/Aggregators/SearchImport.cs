using JobRadar.Api.Features.Scoring;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Aggregators;

public sealed record SearchJob(string Id, string Title, string? Company, string? Location, string Link,
    DateTime? Published = null, string? Description = null, string? Mode = null);
public sealed record SearchResult(string Code, IReadOnlyList<SearchJob> Jobs, TimeSpan? Retry = null);

public sealed class SearchImport(IDbContextFactory<JobRadarDb> factory, TimeProvider clock,
    string key, string kind, TimeSpan interval, Func<CancellationToken, Task<SearchResult>> search)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<string> Run(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        Source source;
        await using (var reservation = await db.Database.BeginTransactionAsync(ct))
        {
            source = await db.Sources.SingleOrDefaultAsync(s => s.SourceKey == key, ct)
                ?? new Source { SourceKey = key, Kind = kind, Enabled = true };
            if (!source.Enabled) return "disabled";
            var now = Now;
            if (source.NextRunAt > now || source.LastAttemptAt + interval > now) return "deferred";
            if (source.Id == 0) db.Sources.Add(source);
            // Reserve before I/O. Timeouts and unsuccessful requests also consume quota.
            source.LastAttemptAt = now;
            source.NextRunAt = now + interval;
            await db.SaveChangesAsync(ct);
            await reservation.CommitAsync(ct);
        }

        var result = await search(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var received = Now;
        if (result.Code != "complete")
        {
            source.LastErrorCode = result.Code;
            if (result.Retry is { } delay && delay > interval)
                source.NextRunAt = delay >= DateTime.MaxValue - received ? DateTime.MaxValue : received + delay;
            if (result.Code == "denied") source.Enabled = false;
        }
        else
        {
            var profile = await ScoreCache.Current(db);
            foreach (var item in result.Jobs)
            {
                var listing = await db.Listings.Where(l => l.SourceId == source.Id && l.ExternalKey == item.Id)
                    .OrderByDescending(l => l.Id).FirstOrDefaultAsync(ct);
                if (listing != null)
                {
                    if (listing.ClosedAt == null) listing.LastSeenAt = received;
                    continue;
                }
                var name = string.IsNullOrWhiteSpace(item.Company) ? "Empresa não informada" : item.Company;
                var company = await db.Companies.FirstOrDefaultAsync(c => c.Name == name, ct);
                if (company == null)
                {
                    company = new Company { Name = name };
                    db.Companies.Add(company);
                    await db.SaveChangesAsync(ct);
                }
                var job = new Job
                {
                    CompanyId = company.Id, Title = item.Title, Location = item.Location,
                    WorkMode = item.Mode, Description = item.Description, ApplyUrl = item.Link, FirstSeenAt = received
                };
                if (profile != null) ScoreCache.Apply(job, profile, received);
                db.Jobs.Add(job);
                await db.SaveChangesAsync(ct);
                db.Listings.Add(new Listing
                {
                    SourceId = source.Id, JobId = job.Id, ExternalKey = item.Id, OriginalUrl = item.Link, PublishedAt = item.Published,
                    FirstSeenAt = received, LastSeenAt = received
                });
            }
            // A bounded search page cannot prove closure of a missing listing.
            source.LastSuccessAt = received;
            source.LastErrorCode = null;
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return result.Code;
    }
}
