using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Collection;

internal sealed record BoardPosting(string Title, string Url, string? CompanyName,
    string? Location, string? Description, DateTime? Published, string? Contract = null, string? WorkMode = null);

internal sealed class BoardImporter(IDbContextFactory<JobRadarDb> factory, TimeProvider clock,
    IOpeningEligibility? eligibility)
{
    public async Task<CollectionResult> ImportAsync(Board board, Dictionary<string, BoardPosting> postings,
        CancellationToken cancellation)
    {
        await using var db = await factory.CreateDbContextAsync(cancellation);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        var source = await db.Sources.SingleAsync(s => s.SourceKey == board.Key, cancellation);
        var existing = await (
            from listing in db.Listings
            join job in db.Jobs on listing.JobId equals job.Id
            where listing.SourceId == source.Id && listing.ClosedAt == null
            select new { Listing = listing, Job = job }
        ).ToDictionaryAsync(x => x.Listing.ExternalKey, cancellation);

        var now = clock.GetUtcNow().UtcDateTime;
        var companies = await (
            from listing in db.Listings
            join job in db.Jobs on listing.JobId equals job.Id
            join company in db.Companies on job.CompanyId equals company.Id
            where listing.SourceId == source.Id
            select new { company.Name, company.Id }
        ).Distinct().ToListAsync(cancellation);
        var ids = companies.GroupBy(c => c.Name).Where(g => g.Count() == 1)
            .ToDictionary(g => g.Key, g => g.Single().Id);
        var discarded = await (
            from listing in db.Listings
            join job in db.Jobs on listing.JobId equals job.Id
            where listing.SourceId == source.Id && job.DiscardedAt != null
            select listing.ExternalKey
        ).ToHashSetAsync(cancellation);
        var eligible = false;
        var additions = new List<(Job Job, Listing Listing)>();
        foreach (var (key, row) in postings)
        {
            Job job;
            Listing listing;
            if (existing.TryGetValue(key, out var match))
            {
                job = match.Job;
                listing = match.Listing;
                listing.LastSeenAt = now;
                if (job.DiscardedAt != null) continue;
            }
            else
            {
                if (discarded.Contains(key)) continue;
                var name = row.CompanyName ?? board.Identifier;
                if (!ids.TryGetValue(name, out var companyId))
                {
                    var company = new Company { Name = name };
                    db.Companies.Add(company);
                    await db.SaveChangesAsync(cancellation);
                    ids[name] = companyId = company.Id;
                }
                job = new Job { CompanyId = companyId, FirstSeenAt = now, Title = row.Title };
                listing = new Listing
                {
                    SourceId = source.Id, ExternalKey = key, FirstSeenAt = now, LastSeenAt = now
                };
                db.Jobs.Add(job);
                additions.Add((job, listing));
            }

            listing.OriginalUrl = row.Url;
            listing.PublishedAt = row.Published ?? listing.PublishedAt;
            job.ApplyUrl = row.Url;
            if (job.Title != row.Title || job.Location != row.Location || job.Description != row.Description ||
                job.Contract != row.Contract || job.WorkMode != row.WorkMode)
            {
                job.Title = row.Title;
                job.Location = row.Location;
                job.Description = row.Description;
                job.Contract = row.Contract;
                job.WorkMode = row.WorkMode;
                job.OverallScore = job.TechnicalPercent = null;
                job.ScoringVersion = job.BreakdownJson = null;
                job.ScoredAt = null;
            }
            eligible |= eligibility?.IsEligible(job) == true;
        }

        await db.SaveChangesAsync(cancellation);
        foreach (var (job, listing) in additions)
        {
            listing.JobId = job.Id;
            db.Listings.Add(listing);
        }
        await db.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
        return new(RunStatus.Complete, eligible);
    }
}
