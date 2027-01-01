using System.Net;
using System.Net.Http.Headers;
using JobRadar.Api.Features.Collection;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

public sealed class AshbyTests : IDbContextFactory<JobRadarDb>, IDisposable
{
    private static readonly Board Board = new(Provider.Ashby, "example");
    private const string Posting = """
        {"id":"00000000-0000-0000-0000-000000000001","isListed":true,"title":" Developer ",
         "jobUrl":"https://jobs.ashbyhq.com/example/00000000-0000-0000-0000-000000000001?tracking=ignored",
         "descriptionPlain":"Example","descriptionHtml":"<b>Ignored</b>","location":" Remote ",
         "publishedAt":"2025-01-01T10:00:00-03:00","isRemote":true,"employmentType":"FullTime"}
        """;
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory();

    private sealed class Handler(string body, HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://api.ashbyhq.com/posting-api/job-board/example", request.RequestUri?.AbsoluteUri);
            var response = new HttpResponseMessage(status) { Content = new StringContent(body) };
            if (status == HttpStatusCode.TooManyRequests)
                response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromHours(1));
            return Task.FromResult(response);
        }
    }

    public AshbyTests()
    {
        using var db = CreateDbContext();
        db.Database.Migrate();
        db.Sources.Add(new Source { Kind = "Ashby", SourceKey = Board.Key, Enabled = true });
        db.SaveChanges();
    }

    public JobRadarDb CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<JobRadarDb>();
        JobRadarDb.Configure(options, Path.Combine(root.FullName, "test.db"));
        return new(options.Options);
    }

    public void Dispose() => root.Delete(true);

    private async Task<CollectionResult> Collect(string body, HttpStatusCode status = HttpStatusCode.OK)
    {
        using var client = new HttpClient(new Handler(body, status));
        return await new AshbyCollector(client, this, TimeProvider.System).CollectAsync(Board, null, default);
    }

    private static string Snapshot(string rows) => $$"""{"apiVersion":"1","jobs":[{{rows}}]}""";

    [Fact]
    public async Task ImportsListedPostingsOnceWithoutTrackingOrHtml()
    {
        var body = Snapshot(Posting + """,{"isListed":false}""");
        Assert.Equal(RunStatus.Complete, (await Collect(body)).Status);
        Assert.Equal(RunStatus.Complete, (await Collect(body)).Status);
        using var db = CreateDbContext();
        var job = Assert.Single(db.Jobs);
        var listing = Assert.Single(db.Listings);
        Assert.Equal("Developer", job.Title);
        Assert.Equal("Example", job.Description);
        Assert.Equal("Remote", job.WorkMode);
        Assert.Equal("FullTime", job.Contract);
        Assert.Equal("https://jobs.ashbyhq.com/example/" + listing.ExternalKey, job.ApplyUrl);
        Assert.Equal(new DateTime(2025, 1, 1, 13, 0, 0, DateTimeKind.Utc), listing.PublishedAt);
    }

    [Fact]
    public async Task AcceptsEmptyBoard()
    {
        var result = await Collect(Snapshot(""));
        Assert.Equal(RunStatus.Complete, result.Status);
        Assert.False(result.HasEligibleOpening);
        using var db = CreateDbContext();
        Assert.Empty(db.Companies);
    }

    [Fact]
    public async Task RejectsDuplicateIdsAndMismatchedBoardsBeforeWriting()
    {
        Assert.Equal(RunStatus.Partial, (await Collect(Snapshot(Posting + "," + Posting))).Status);
        Assert.Equal(RunStatus.Partial, (await Collect(Snapshot(Posting.Replace("/example/", "/other/")))).Status);
        using var db = CreateDbContext();
        Assert.Empty(db.Listings);
        Assert.Empty(db.Jobs);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("""{"apiVersion":"2","jobs":[]}""")]
    [InlineData("""{"apiVersion":"1","jobs":[{}]}""")]
    [InlineData("""{"apiVersion":"1"}""")]
    public async Task InvalidSnapshotPreservesExistingListing(string body)
    {
        await Collect(Snapshot(Posting));
        Assert.Equal(RunStatus.Partial, (await Collect(body)).Status);
        using var db = CreateDbContext();
        Assert.Null(Assert.Single(db.Listings).ClosedAt);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, RunStatus.BoardNotFound)]
    [InlineData(HttpStatusCode.TooManyRequests, RunStatus.RateLimited)]
    [InlineData(HttpStatusCode.Forbidden, RunStatus.Failed)]
    public async Task DistinguishesHttpFailures(HttpStatusCode status, RunStatus expected)
    {
        var result = await Collect("", status);
        Assert.Equal(expected, result.Status);
        if (status == HttpStatusCode.TooManyRequests) Assert.Equal(TimeSpan.FromHours(1), result.RetryAfter);
    }
}
