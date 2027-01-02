using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.WebUtilities;

namespace JobRadar.Api.Features.Adzuna;

public sealed class AdzunaOptions
{
    public bool Enabled { get; init; }
    public bool PlanVerified { get; init; }
    public string? AppId { get; init; }
    public string? AppKey { get; init; }
    public string? Query { get; init; }
    public int DailyBudget { get; init; }
    public int WeeklyBudget { get; init; }
    public int MonthlyBudget { get; init; }

    public string Status =>
        !Enabled ? "disabled" :
        !PlanVerified || DailyBudget <= 0 || WeeklyBudget <= 0 || MonthlyBudget <= 0 ? "plan" :
        string.IsNullOrWhiteSpace(AppId) || string.IsNullOrWhiteSpace(AppKey) ? "credentials" :
        string.IsNullOrWhiteSpace(Query) || Query.Length > 100 ? "query" : "ready";

    // Space attempts evenly across the longest calendar month. Never burst on restart.
    public TimeSpan Interval => Status != "ready" ? TimeSpan.MaxValue : TimeSpan.FromSeconds(Math.Ceiling(new[]
    {
        6 * 3600d, 86400d / DailyBudget, 7 * 86400d / WeeklyBudget, 31 * 86400d / MonthlyBudget
    }.Max()));
}

public sealed record AdzunaJob(string Id, string Title, string? Company, string? Location, string Link);
public sealed record SearchResult(string Code, IReadOnlyList<AdzunaJob> Jobs, TimeSpan? Retry = null);

public sealed class AdzunaClient(HttpClient http, AdzunaOptions options, TimeProvider clock)
{
    private sealed record Label([property: JsonPropertyName("display_name")] string? Name);
    private sealed record Item(string? Id, string? Title, Label? Company, Label? Location,
        [property: JsonPropertyName("redirect_url")] string? Link);
    private sealed record Response(Item?[]? Results);

    private static bool Valid(string? link)
    {
        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            !uri.IsDefaultPort || uri.UserInfo != "" || uri.Host is not
                ("www.adzuna.com.br" or "adzuna.com.br" or "www.adzuna.com" or "adzuna.com")) return false;
        var keys = QueryHelpers.ParseQuery(uri.Query);
        return uri.AbsolutePath.Length > 1 && !keys.ContainsKey("app_key") && !keys.ContainsKey("app_id");
    }

    public async Task<SearchResult> Search(CancellationToken ct)
    {
        if (options.Status != "ready") return new(options.Status, []);
        var url = QueryHelpers.AddQueryString("https://api.adzuna.com/v1/api/jobs/br/search/1",
            new Dictionary<string, string?>
            {
                ["app_id"] = options.AppId, ["app_key"] = options.AppKey,
                ["what"] = options.Query, ["results_per_page"] = "20", ["sort_by"] = "date"
            });
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Accept.ParseAdd("application/json");
            using var response = await http.SendAsync(request, ct);
            if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
            {
                var retry = response.Headers.RetryAfter;
                return new("deferred", [], retry?.Delta ?? retry?.Date - clock.GetUtcNow());
            }
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return new("denied", []);
            if (response.StatusCode != HttpStatusCode.OK) return new("failed", []);
            var snapshot = await response.Content.ReadFromJsonAsync<Response>(ct);
            if (snapshot?.Results is not { Length: <= 20 } items) return new("invalid", []);
            var jobs = new Dictionary<string, AdzunaJob>();
            foreach (var item in items)
            {
                if (item == null || item.Id is not { Length: > 0 and <= 64 } || !item.Id.All(char.IsAsciiDigit) ||
                    string.IsNullOrWhiteSpace(item.Title) || !Valid(item.Link)) return new("invalid", []);
                jobs.TryAdd(item.Id, new(item.Id, item.Title.Trim(), item.Company?.Name?.Trim(),
                    item.Location?.Name?.Trim(), item.Link!));
            }
            return new("complete", jobs.Values.ToArray());
        }
        catch (Exception e) when (e is JsonException or HttpRequestException or TaskCanceledException or NotSupportedException)
        {
            // Never propagate a request URL or provider body into diagnostics.
            return new("failed", []);
        }
    }
}
