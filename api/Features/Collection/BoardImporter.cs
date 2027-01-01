using JobRadar.Api.Features.Scoring;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Collection;

internal sealed record BoardPosting(string Title, string Url, string? CompanyName,
    string? Location, string? Description, DateTime? Published, string? Contract = null, string? WorkMode = null,
    string? RequisitionKey = null);

internal sealed class BoardImporter(IDbContextFactory<JobRadarDb> factory, TimeProvider clock,
    IOpeningEligibility? eligibility)
{
    public async Task<CollectionResult> ImportAsync(Board board, Dictionary<string, BoardPosting> postings,
        CancellationToken cancellation)
    {
        await using var db = await factory.CreateDbContextAsync(cancellation);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        var source = await db.Sources.SingleAsync(s => s.SourceKey == board.Key, cancellation);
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
        var urls = postings.Values.Select(p => p.Url).ToArray();
        var keys = postings.Values.Select(p => p.RequisitionKey).OfType<string>().ToArray();
        var history = await (
            from listing in db.Listings
            join job in db.Jobs on listing.JobId equals job.Id
            where listing.SourceId == source.Id || urls.Contains(listing.OriginalUrl!) ||
                keys.Contains(listing.RequisitionKey!)
            orderby listing.Id descending
            select new { Listing = listing, Job = job }
        ).ToListAsync(cancellation);
        var existing = history.Where(x => x.Listing.SourceId == source.Id && x.Listing.ClosedAt == null)
            .ToDictionary(x => x.Listing.ExternalKey);
        var prior = history.Where(x => x.Listing.SourceId == source.Id)
            .GroupBy(x => x.Listing.ExternalKey).ToDictionary(g => g.Key, g => g.First());
        var requisitions = new Dictionary<Job, string>();
        var identities = new Dictionary<string, HashSet<Job>>();
        void Remember(string? identity, Job job)
        {
            if (identity is null) return;
            if (!identities.TryGetValue(identity, out var matches)) identities[identity] = matches = [];
            matches.Add(job);
        }
        foreach (var item in history.Where(x => x.Listing.ClosedAt == null))
        {
            Remember(item.Listing.OriginalUrl, item.Job);
            Remember(item.Listing.RequisitionKey, item.Job);
            if (item.Listing.SourceId == source.Id && item.Listing.RequisitionKey is { } req)
                requisitions.TryAdd(item.Job, req);
        }

        var retiring = existing.Where(x => !postings.ContainsKey(x.Key))
            .Select(x => x.Value.Listing).ToList();
        foreach (var listing in retiring) listing.ClosedAt = now;
        var profile = await ScoreCache.Current(db);
        var eligible = false;
        var additions = new List<(Job Job, Listing Listing)>();
        foreach (var (key, row) in postings)
        {
            Job job;
            Listing listing;
            prior.TryGetValue(key, out var previous);
            var previousKey = previous?.Listing.RequisitionKey;
            var changedCycle = previousKey != null && row.RequisitionKey != null &&
                previousKey != row.RequisitionKey;
            if (existing.TryGetValue(key, out var match) && !changedCycle)
            {
                job = match.Job;
                listing = match.Listing;
                listing.LastSeenAt = now;
            }
            else
            {
                if (match != null)
                {
                    match.Listing.ClosedAt = now;
                    retiring.Add(match.Listing);
                }
                var candidates = new HashSet<Job>();
                if (row.RequisitionKey != null && identities.TryGetValue(row.RequisitionKey, out var byKey))
                    candidates.UnionWith(byKey);
                if (!changedCycle && identities.TryGetValue(row.Url, out var byUrl))
                    candidates.UnionWith(byUrl);
                if (!changedCycle && previous != null) candidates.Add(previous.Job);
                // A shared URL cannot override contradictory scoped requisitions.
                if (row.RequisitionKey is { } incoming)
                    candidates.RemoveWhere(j => requisitions.TryGetValue(j, out var known) && known != incoming);

                if (candidates.Count == 1)
                {
                    job = candidates.Single();
                    job.ClosedAt = null;
                }
                else
                {
                    var name = row.CompanyName ?? board.Identifier;
                    if (!ids.TryGetValue(name, out var companyId))
                    {
                        var company = new Company { Name = name };
                        db.Companies.Add(company);
                        await db.SaveChangesAsync(cancellation);
                        ids[name] = companyId = company.Id;
                    }
                    job = new Job { CompanyId = companyId, FirstSeenAt = now, Title = row.Title };
                    if (changedCycle && previous!.Job.CompanyId == companyId)
                        job.PreviousJobId = previous.Job.Id;
                    db.Jobs.Add(job);
                }
                listing = new Listing
                {
                    SourceId = source.Id, ExternalKey = key, FirstSeenAt = now, LastSeenAt = now
                };
                additions.Add((job, listing));
            }

            listing.RequisitionKey = row.RequisitionKey ?? listing.RequisitionKey;
            Remember(listing.RequisitionKey, job);
            if (listing.RequisitionKey is { } requisition) requisitions[job] = requisition;
            if (job.DiscardedAt != null) continue;
            Remember(row.Url, job);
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
            if (profile != null)
            {
                var score = ScoreCache.Apply(job, profile, now);
                eligible |= score.Eligible && score.Area > 0;
            }
            else eligible |= eligibility?.IsEligible(job) == true;
        }

        await db.SaveChangesAsync(cancellation);
        foreach (var (job, listing) in additions)
        {
            listing.JobId = job.Id;
            db.Listings.Add(listing);
        }
        await db.SaveChangesAsync(cancellation);
        if (retiring.Count > 0)
        {
            var affected = retiring.Select(l => l.JobId).ToHashSet();
            var remaining = await db.Listings.Where(l => affected.Contains(l.JobId) && l.ClosedAt == null)
                .Select(l => new { l.JobId, l.OriginalUrl }).ToListAsync(cancellation);
            var live = remaining.ToLookup(l => l.JobId, l => l.OriginalUrl);
            foreach (var job in existing.Values.Select(x => x.Job).Distinct().Where(j => affected.Contains(j.Id)))
            {
                if (!live.Contains(job.Id)) job.ClosedAt = now;
                else if (job.DiscardedAt == null && !live[job.Id].Contains(job.ApplyUrl))
                    job.ApplyUrl = live[job.Id].FirstOrDefault(url => url != null);
            }
            await db.SaveChangesAsync(cancellation);
        }
        await transaction.CommitAsync(cancellation);
        return new(RunStatus.Complete, eligible);
    }
}
