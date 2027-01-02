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
    internal sealed record Location(string? Name);
    internal sealed record Posting(long Id, string? Title, Location? Location, string? Content,
        [property: JsonPropertyName("internal_job_id")] long? InternalId,
        [property: JsonPropertyName("absolute_url")] string? AbsoluteUrl,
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

        var postings = new Dictionary<string, BoardPosting>();
        foreach (var row in rows)
        {
            if (row is null || row.Id <= 0 || string.IsNullOrWhiteSpace(row.Title))
                return new(RunStatus.Partial);
            var key = row.Id.ToString(CultureInfo.InvariantCulture);
            var careerUrl = board.CareerUrl(key);
            if (careerUrl != null && row.AbsoluteUrl != careerUrl) return new(RunStatus.Partial);
            var link = careerUrl ?? PublicPostingUrl(row.AbsoluteUrl) ?? $"https://job-boards.greenhouse.io/{board.Identifier}/jobs/{key}";
            if (!postings.TryAdd(key, new(row.Title.Trim(), link, Clean(row.CompanyName),
                Clean(row.Location?.Name), PlainText(row.Content), row.Published?.UtcDateTime,
                RequisitionKey: row.InternalId > 0 ? $"{board.Key}:{row.InternalId}" : null)))
                return new(RunStatus.Partial);
        }

        return await new BoardImporter(factory, clock, eligibility).ImportAsync(board, postings, cancellation);
    }

    // Only use public, posting-specific routes. Never match on a generic careers page.
    private static string? PublicPostingUrl(string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            !uri.IsDefaultPort || uri.UserInfo.Length != 0) return null;
        var parts = uri.AbsolutePath.Trim('/').Split('/');
        if (!Regex.IsMatch(parts[0], @"\A[a-zA-Z0-9_-]{1,100}\z")) return null;
        if (uri.Host is "jobs.lever.co" or "jobs.ashbyhq.com" && parts.Length == 2 &&
            Guid.TryParseExact(parts[1], "D", out var id) && id != Guid.Empty)
            return $"https://{uri.Host}/{parts[0]}/{id:D}";
        if (uri.Host is "boards.greenhouse.io" or "job-boards.greenhouse.io" &&
            parts.Length == 3 && parts[1] == "jobs" && long.TryParse(parts[2], out var number) && number > 0)
            return $"https://job-boards.greenhouse.io/{parts[0]}/jobs/{number}";
        return null;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    internal static string? PlainText(string? content)
    {
        if (content is null) return null;
        var text = Regex.Replace(WebUtility.HtmlDecode(content), @"</?[a-zA-Z][^>]*>", " ",
            RegexOptions.NonBacktracking);
        return Clean(WebUtility.HtmlDecode(text));
    }
}
