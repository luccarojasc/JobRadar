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

        var postings = new Dictionary<string, BoardPosting>();
        foreach (var row in rows)
        {
            if (row is null || row.Id <= 0 || string.IsNullOrWhiteSpace(row.Title))
                return new(RunStatus.Partial);
            var key = row.Id.ToString(CultureInfo.InvariantCulture);
            var link = $"https://job-boards.greenhouse.io/{board.Identifier}/jobs/{key}";
            if (!postings.TryAdd(key, new(row.Title.Trim(), link, Clean(row.CompanyName),
                Clean(row.Location?.Name), PlainText(row.Content), row.Published?.UtcDateTime)))
                return new(RunStatus.Partial);
        }

        return await new BoardImporter(factory, clock, eligibility).ImportAsync(board, postings, cancellation);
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
