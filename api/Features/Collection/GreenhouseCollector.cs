using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Collection;

public interface IOpeningEligibility
{
    bool IsEligible(Job job);
}

public sealed class GreenhouseCollector(HttpClient client, IDbContextFactory<JobRadarDb> factory,
    TimeProvider clock, IOpeningEligibility? eligibility = null) : IBoardCollector
{
    public Provider Provider => Provider.Greenhouse;

    private sealed record Metadata(int? Total);
    private sealed record Location(string? Name);
    private sealed record Posting(long Id, string? Title, Location? Location, string? Content,
        [property: JsonPropertyName("company_name")] string? CompanyName,
        [property: JsonPropertyName("first_published")] DateTimeOffset? Published);
    private sealed record Snapshot(Posting?[]? Jobs, Metadata? Meta);

    public async Task<CollectionResult> CollectAsync(Board board, string? cursor, CancellationToken cancellation)
    {
        if (board.Provider != Provider || !Regex.IsMatch(board.Identifier, @"\A[a-zA-Z0-9_-]{1,100}\z"))
            return new(RunStatus.Failed);

        var url = $"https://boards-api.greenhouse.io/v1/boards/{board.Identifier}/jobs?content=true";
        using var response = await client.GetAsync(url, cancellation);
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            var retry = response.Headers.RetryAfter;
            return new(RunStatus.RateLimited, RetryAfter: retry?.Delta ?? retry?.Date - clock.GetUtcNow());
        }
        if (response.StatusCode != HttpStatusCode.OK) return new(RunStatus.Failed);

        Snapshot? snapshot;
        try
        {
            snapshot = await response.Content.ReadFromJsonAsync<Snapshot>(cancellation);
        }
        catch (JsonException)
        {
            return new(RunStatus.Partial);
        }

        if (snapshot?.Jobs is not { } rows || snapshot.Meta?.Total != rows.Length)
            return new(RunStatus.Partial);

        var postings = new Dictionary<string, Posting>();
        foreach (var row in rows)
        {
            if (row is null || row.Id <= 0 || string.IsNullOrWhiteSpace(row.Title) ||
                !postings.TryAdd(row.Id.ToString(CultureInfo.InvariantCulture), row))
                return new(RunStatus.Partial);
        }

        return await ImportAsync(board, postings, cancellation);
    }

    private async Task<CollectionResult> ImportAsync(Board board, Dictionary<string, Posting> postings,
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
                var name = Clean(row.CompanyName) ?? board.Identifier;
                if (!ids.TryGetValue(name, out var companyId))
                {
                    var company = new Company { Name = name };
                    db.Companies.Add(company);
                    await db.SaveChangesAsync(cancellation);
                    ids[name] = companyId = company.Id;
                }
                job = new Job { CompanyId = companyId, FirstSeenAt = now, Title = row.Title!.Trim() };
                listing = new Listing
                {
                    SourceId = source.Id, ExternalKey = key, FirstSeenAt = now, LastSeenAt = now
                };
                db.Jobs.Add(job);
                additions.Add((job, listing));
            }

            // Derive the public URL from the verified board and numeric posting ID.
            listing.OriginalUrl = $"https://job-boards.greenhouse.io/{board.Identifier}/jobs/{key}";
            listing.PublishedAt = row.Published?.UtcDateTime ?? listing.PublishedAt;
            job.ApplyUrl = listing.OriginalUrl;
            var title = row.Title!.Trim();
            var location = Clean(row.Location?.Name);
            var description = PlainText(row.Content);
            if (job.Title != title || job.Location != location || job.Description != description)
            {
                job.Title = title;
                job.Location = location;
                job.Description = description;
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

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? PlainText(string? content)
    {
        if (content is null) return null;
        var text = Regex.Replace(WebUtility.HtmlDecode(content), @"</?[a-zA-Z][^>]*>", " ",
            RegexOptions.NonBacktracking);
        return Clean(WebUtility.HtmlDecode(text));
    }
}
