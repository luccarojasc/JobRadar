using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using JobRadar.Api.Features.Collection;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

public sealed class LeverTests : IDbContextFactory<JobRadarDb>, IDisposable
{
    private static readonly Board Board = new(Provider.Lever, "example");
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory();
    private readonly Pages pages = new();
    private readonly HttpClient client;

    private sealed class Pages : HttpMessageHandler
    {
        public Queue<(HttpStatusCode Code, string Body)> Responses { get; } = new();
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Requests.Add(request.RequestUri!.AbsoluteUri);
            var (code, body) = Responses.Dequeue();
            var response = new HttpResponseMessage(code) { Content = new StringContent(body) };
            if (code == HttpStatusCode.TooManyRequests)
                response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromHours(1));
            return Task.FromResult(response);
        }
    }

    public LeverTests()
    {
        client = new HttpClient(pages);
        using var db = CreateDbContext();
        db.Database.Migrate();
        db.Sources.Add(new Source { Kind = "Lever", SourceKey = Board.Key, Enabled = true });
        db.SaveChanges();
    }

    public JobRadarDb CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<JobRadarDb>();
        JobRadarDb.Configure(options, Path.Combine(root.FullName, "test.db"));
        return new(options.Options);
    }

    public void Dispose()
    {
        client.Dispose();
        root.Delete(true);
    }

    private static string Page(int start, int count) =>
        JsonSerializer.Serialize(Enumerable.Range(start, count).Select(i => new
        {
            id = $"00000000-0000-0000-0000-{i:D12}", text = " Developer ",
            categories = new { location = " Remote ", commitment = "Full-time" },
            workplaceType = "remote", createdAt = 1000,
            descriptionPlain = "Example", additionalPlain = "Details",
            hostedUrl = "https://example.org/?tracking=ignored"
        }));

    private Task<CollectionResult> Collect() =>
        new LeverCollector(client, this, TimeProvider.System).CollectAsync(Board, null, default);

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public async Task FollowsOffsetsAndReplaysSafely(int finalCount)
    {
        for (int i = 0; i < 2; i++)
        {
            pages.Responses.Enqueue((HttpStatusCode.OK, Page(1, 50)));
            pages.Responses.Enqueue((HttpStatusCode.OK, Page(51, finalCount)));
            Assert.Equal(RunStatus.Complete, (await Collect()).Status);
        }
        const string url = "https://api.lever.co/v0/postings/example?mode=json&skip=";
        Assert.Equal(url + "0&limit=50", pages.Requests[0]);
        Assert.Equal(url + "50&limit=50", pages.Requests[1]);
        using var db = CreateDbContext();
        Assert.Equal(50 + finalCount, db.Jobs.Count());
        Assert.Equal(50 + finalCount, db.Listings.Count());
        Assert.Single(db.Companies);
        var listing = db.Listings.First();
        Assert.Equal("https://jobs.lever.co/example/" + listing.ExternalKey, listing.OriginalUrl);
        Assert.Equal(DateTime.UnixEpoch.AddSeconds(1), listing.PublishedAt);
        var job = db.Jobs.First();
        Assert.Equal("Developer", job.Title);
        Assert.Equal("Remote", job.Location);
        Assert.Equal("Full-time", job.Contract);
        Assert.Equal("remote", job.WorkMode);
        Assert.Equal("Example\n\nDetails", job.Description);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, RunStatus.Partial)]
    [InlineData(HttpStatusCode.NotFound, RunStatus.Partial)]
    [InlineData(HttpStatusCode.BadGateway, RunStatus.Partial)]
    [InlineData(HttpStatusCode.TooManyRequests, RunStatus.RateLimited)]
    public async Task InterruptedOrRepeatedPageDoesNotCommit(HttpStatusCode code, RunStatus expected)
    {
        pages.Responses.Enqueue((HttpStatusCode.OK, Page(1, 50)));
        pages.Responses.Enqueue((code, Page(1, 50)));
        var result = await Collect();
        Assert.Equal(expected, result.Status);
        if (expected == RunStatus.RateLimited) Assert.Equal(TimeSpan.FromHours(1), result.RetryAfter);
        using var db = CreateDbContext();
        Assert.Empty(db.Companies);
        Assert.Empty(db.Listings);
        Assert.Empty(db.Jobs);
    }

    [Fact]
    public async Task MissingBoardPreservesListingsAndDefersRepeatedFailures()
    {
        pages.Responses.Enqueue((HttpStatusCode.OK, Page(1, 1)));
        await Collect();
        var collector = new LeverCollector(client, this, TimeProvider.System);
        var scheduler = new BoardScheduler(new([Board]), [collector], this, TimeProvider.System);
        foreach (var days in new[] { 1, 7 })
        {
            using var db = CreateDbContext();
            db.Sources.ExecuteUpdate(set => set.SetProperty(s => s.NextRunAt, DateTime.UnixEpoch));
            pages.Responses.Enqueue((HttpStatusCode.NotFound, "{}"));
            var before = DateTime.UtcNow;
            await scheduler.RunDueAsync(default);
            var source = db.Sources.Single();
            Assert.Equal("BoardNotFound", source.LastErrorCode);
            Assert.InRange(source.NextRunAt!.Value, before.AddDays(days), DateTime.UtcNow.AddDays(days));
            Assert.Null(db.Listings.Single().ClosedAt);
            Assert.Null(db.Jobs.Single().ClosedAt);
        }
    }
}
