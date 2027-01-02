using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using HtmlAgilityPack;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Aggregators;

public sealed class Remotive(HttpClient http, IDbContextFactory<JobRadarDb> factory, TimeProvider clock)
{
    public const string Key = "Remotive:latest";
    private sealed record Page([property: JsonPropertyName("job-count")] int? Count, Row?[]? Jobs);
    private sealed record Row(long Id, string? Url, string? Title, string? Description,
        [property: JsonPropertyName("company_name")] string? Company,
        [property: JsonPropertyName("candidate_required_location")] string? Location,
        [property: JsonPropertyName("publication_date")] string? Published);

    public Task<string> Run(CancellationToken ct) =>
        new SearchImport(factory, clock, Key, "Remotive", TimeSpan.FromHours(6), Search).Run(ct);

    private static string? PlainText(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return null;
        var document = new HtmlDocument { OptionMaxNestedChildNodes = 100 };
        document.LoadHtml(html);
        var text = document.DocumentNode.Descendants("#text")
            .Where(n => !n.Ancestors().Any(a => a.Name is "script" or "style"))
            .Select(n => WebUtility.HtmlDecode(n.InnerText).Trim()).Where(t => t.Length > 0);
        return string.Join(" ", text);
    }

    private async Task<SearchResult> Search(CancellationToken ct)
    {
        try
        {
            using var response = await http.GetAsync("https://remotive.com/api/remote-jobs?limit=100", ct);
            if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
            {
                var retry = response.Headers.RetryAfter;
                return new("deferred", [], retry?.Delta ?? retry?.Date - clock.GetUtcNow());
            }
            if (response.StatusCode != HttpStatusCode.OK) return new("failed", []);
            var page = await response.Content.ReadFromJsonAsync<Page>(ct);
            if (page?.Jobs is not { Length: <= 100 } rows || page.Count != rows.Length) return new("invalid", []);
            var jobs = new Dictionary<string, SearchJob>();
            foreach (var row in rows)
            {
                if (row == null || row.Id <= 0 || string.IsNullOrWhiteSpace(row.Title) ||
                    string.IsNullOrWhiteSpace(row.Company) ||
                    !Uri.TryCreate(row.Url, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
                    uri.Host != "remotive.com" || uri.UserInfo != "" || !uri.IsDefaultPort ||
                    !uri.AbsolutePath.StartsWith("/remote-jobs/", StringComparison.Ordinal) ||
                    uri.AbsolutePath.Length <= "/remote-jobs/".Length ||
                    !DateTimeOffset.TryParse(row.Published, CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal, out var published)) return new("invalid", []);
                var id = row.Id.ToString(CultureInfo.InvariantCulture);
                jobs.TryAdd(id, new(id, row.Title.Trim(), row.Company.Trim(), row.Location?.Trim(),
                    row.Url, published.UtcDateTime, PlainText(row.Description), "remote"));
            }
            return new("complete", jobs.Values.ToArray());
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException
            or NotSupportedException or ArgumentException or InvalidOperationException or ApplicationException)
        {
            return new("failed", []);
        }
    }
}
