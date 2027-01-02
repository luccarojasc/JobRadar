using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Collection;

public sealed class LeverCollector(HttpClient client, IDbContextFactory<JobRadarDb> factory,
    TimeProvider clock, IOpeningEligibility? eligibility = null) : IBoardCollector
{
    private const int PageSize = 50;
    private const int MaxPages = 200;

    public Provider Provider => Provider.Lever;

    internal sealed record Categories(string? Location, string? Commitment);
    internal sealed record Posting(Guid Id, string? Text, Categories? Categories, string? WorkplaceType,
        string? DescriptionPlain, string? AdditionalPlain, long? CreatedAt);

    public async Task<CollectionResult> CollectAsync(Board board, string? cursor, CancellationToken cancellation)
    {
        if (board.Provider != Provider || !Regex.IsMatch(board.Identifier, @"\A[a-zA-Z0-9_-]{1,100}\z"))
            return new(RunStatus.Failed);

        var postings = new Dictionary<string, BoardPosting>();
        for (var page = 0; page < MaxPages; page++)
        {
            var url = $"https://api.lever.co/v0/postings/{board.Identifier}?mode=json&skip={page * PageSize}&limit={PageSize}";
            using var response = await client.GetAsync(url, cancellation);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var retry = response.Headers.RetryAfter;
                return new(RunStatus.RateLimited, RetryAfter: retry?.Delta ?? retry?.Date - clock.GetUtcNow());
            }
            if (response.StatusCode == HttpStatusCode.NotFound && page == 0)
                return new(RunStatus.BoardNotFound);
            if (response.StatusCode != HttpStatusCode.OK)
                return new(page == 0 ? RunStatus.Failed : RunStatus.Partial);

            Posting?[]? rows;
            try
            {
                rows = await response.Content.ReadFromJsonAsync<Posting?[]>(cancellation);
            }
            catch (JsonException)
            {
                return new(RunStatus.Partial);
            }
            if (rows is null || rows.Length > PageSize) return new(RunStatus.Partial);

            foreach (var row in rows)
            {
                if (row is null || row.Id == Guid.Empty || string.IsNullOrWhiteSpace(row.Text) ||
                    row.CreatedAt is < 0 or > 253402300799999)
                    return new(RunStatus.Partial);

                var key = row.Id.ToString("D");
                var link = $"https://jobs.lever.co/{board.Identifier}/{key}";
                var text = string.Join("\n\n", new[] { row.DescriptionPlain, row.AdditionalPlain }
                    .Where(value => !string.IsNullOrWhiteSpace(value)));
                var posting = new BoardPosting(row.Text.Trim(), link, null, Clean(row.Categories?.Location),
                    Clean(text), row.CreatedAt is long ms ? DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime : null,
                    Clean(row.Categories?.Commitment), Clean(row.WorkplaceType));
                if (!postings.TryAdd(key, posting)) return new(RunStatus.Partial);
            }

            // Only the final short page proves the end of this unfiltered listing.
            if (rows.Length < PageSize)
                return await new BoardImporter(factory, clock, eligibility).ImportAsync(board, postings, cancellation);
        }
        return new(RunStatus.Partial);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
