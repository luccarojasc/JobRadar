using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Collection;

public sealed class AshbyCollector(HttpClient client, IDbContextFactory<JobRadarDb> factory,
    TimeProvider clock, IOpeningEligibility? eligibility = null) : IBoardCollector
{
    public Provider Provider => Provider.Ashby;

    internal sealed record Snapshot(string? ApiVersion, Posting?[]? Jobs);
    internal sealed record Posting(Guid Id, bool? IsListed, string? Title, string? Location,
        string? DescriptionPlain, DateTimeOffset? PublishedAt, string? EmploymentType,
        string? WorkplaceType, bool? IsRemote, string? JobUrl);

    public async Task<CollectionResult> CollectAsync(Board board, string? cursor, CancellationToken cancellation)
    {
        if (board.Provider != Provider || !Regex.IsMatch(board.Identifier, @"\A[a-zA-Z0-9_-]{1,100}\z"))
            return new(RunStatus.Failed);

        var url = $"https://api.ashbyhq.com/posting-api/job-board/{board.Identifier}";
        using var response = await client.GetAsync(url, cancellation);
        if (response.StatusCode == HttpStatusCode.NotFound) return new(RunStatus.BoardNotFound);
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

        if (snapshot is not { ApiVersion: "1", Jobs: { } rows }) return new(RunStatus.Partial);
        var postings = new Dictionary<string, BoardPosting>();
        foreach (var row in rows)
        {
            if (row?.IsListed is null) return new(RunStatus.Partial);
            if (!row.IsListed.Value) continue;
            if (row.Id == Guid.Empty || string.IsNullOrWhiteSpace(row.Title)) return new(RunStatus.Partial);

            var key = row.Id.ToString("D");
            var canonical = new Uri($"https://jobs.ashbyhq.com/{board.Identifier}/{key}");
            if (!Uri.TryCreate(row.JobUrl, UriKind.Absolute, out var link) ||
                link.GetLeftPart(UriPartial.Path) != canonical.AbsoluteUri)
                return new(RunStatus.Partial);

            var mode = Clean(row.WorkplaceType) ?? (row.IsRemote == true ? "Remote" : null);
            var posting = new BoardPosting(row.Title.Trim(), canonical.AbsoluteUri, null,
                Clean(row.Location), Clean(row.DescriptionPlain), row.PublishedAt?.UtcDateTime,
                Clean(row.EmploymentType), mode);
            if (!postings.TryAdd(key, posting)) return new(RunStatus.Partial);
        }

        return await new BoardImporter(factory, clock, eligibility).ImportAsync(board, postings, cancellation);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
