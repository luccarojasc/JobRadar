using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Headers;
using JobRadar.Api.Features.Collection;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

public sealed class GreenhouseTests : IDbContextFactory<JobRadarDb>, IDisposable
{
    private const string Snapshot = """
        {"meta":{"total":2},"jobs":[
          {"id":21,"title":"  Developer  ","company_name":"Example","location":{"name":" Remote "},
           "absolute_url":"https://example.org/?private=ignored","first_published":"2025-03-01T12:00:00-03:00",
           "content":"&lt;p&gt;Build tools &amp;amp; services&lt;/p&gt;"},
          {"id":22,"title":"Developer","company_name":"Example"}]}
        """;
    private static readonly Board Board = new(Provider.Greenhouse, "example");
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory();
    private readonly FakeHandler handler = new();
    private readonly HttpClient client;

    private sealed class FakeHandler : HttpMessageHandler
    {
        public string Body = Snapshot;
        public HttpStatusCode Status = HttpStatusCode.OK;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://boards-api.greenhouse.io/v1/boards/example/jobs?content=true",
                request.RequestUri?.AbsoluteUri);
            var response = new HttpResponseMessage(Status) { Content = new StringContent(Body) };
            if ((int)Status == 429)
                response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromHours(2));
            return Task.FromResult(response);
        }
    }

    private sealed class Match : IOpeningEligibility
    {
        public bool IsEligible(Job job) => job.Location == "Remote";
    }

    public GreenhouseTests()
    {
        client = new HttpClient(handler);
        using var db = CreateDbContext();
        db.Database.Migrate();
        db.Sources.Add(new Source { SourceKey = Board.Key, Kind = "Greenhouse", Enabled = true });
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

    private Task<CollectionResult> ImportAsync(IOpeningEligibility? eligibility = null) =>
        new GreenhouseCollector(client, this, TimeProvider.System, eligibility).CollectAsync(Board, null, default);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RegistrationFollowsConfigurationWithoutStartingNetworkWork(bool enabled)
    {
        await using var app = Program.CreateApp([$"--Collection:Greenhouse={enabled}"],
            dataDirectory: root.FullName);
        var adapters = app.Services.GetServices<IBoardCollector>().OfType<GreenhouseCollector>();
        Assert.Equal(enabled, adapters.Any());
    }

    [Fact]
    public async Task ReplaysWithoutDuplicatesAndRefreshesOnlySourceData()
    {
        Assert.False((await ImportAsync()).HasEligibleOpening);
        using var db = CreateDbContext();
        var job = db.Jobs.Single(j => j.Location == "Remote");
        var listing = db.Listings.Single(l => l.ExternalKey == "21");
        Assert.Equal("Developer", job.Title);
        Assert.Equal("Build tools & services", job.Description);
        Assert.Equal("https://job-boards.greenhouse.io/example/jobs/21", job.ApplyUrl);
        Assert.Equal(new DateTime(2025, 3, 1, 15, 0, 0, DateTimeKind.Utc), listing.PublishedAt);
        job.Note = "keep";
        job.OverallScore = 80;
        db.SaveChanges();
        handler.Body = Snapshot.Replace("Build tools", "Maintain tools");
        Assert.True((await ImportAsync(new Match())).HasEligibleOpening);
        db.Entry(job).Reload();
        Assert.Equal("Maintain tools & services", job.Description);
        Assert.Equal("keep", job.Note);
        Assert.Null(job.OverallScore);
        Assert.Single(db.Companies);
        Assert.Equal(2, db.Jobs.Count());
        Assert.Equal(2, db.Listings.Count());
    }

    [Fact]
    public async Task ReplayDoesNotRestoreDiscardedContent()
    {
        await ImportAsync();
        using var db = CreateDbContext();
        var job = db.Jobs.Single(j => j.Location != null);
        job.DiscardedAt = DateTime.UtcNow;
        job.Description = null;
        db.SaveChanges();
        await ImportAsync();
        db.Entry(job).Reload();
        Assert.Null(job.Description);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("""{"jobs":[]}""")]
    [InlineData("""{"jobs":[{"id":1,"title":"Test"}],"meta":{"total":2}}""")]
    [InlineData("""{"jobs":[{"id":1,"title":"A"},{"id":1,"title":"B"}],"meta":{"total":2}}""")]
    [InlineData("""{"jobs":[{"id":1,"title":"A"},null],"meta":{"total":2}}""")]
    public async Task PartialSnapshotCannotWriteOrCloseListings(string invalid)
    {
        await ImportAsync();
        handler.Body = invalid;
        Assert.Equal(RunStatus.Partial, (await ImportAsync()).Status);
        using var db = CreateDbContext();
        Assert.Equal(2, db.Listings.Count(l => l.ClosedAt == null));
        Assert.Equal(2, db.Jobs.Count());
    }

    [Fact]
    public async Task HonorsProviderCooldownAndRejectsRedirects()
    {
        handler.Status = HttpStatusCode.TooManyRequests;
        var result = await ImportAsync();
        Assert.Equal(RunStatus.RateLimited, result.Status);
        Assert.Equal(TimeSpan.FromHours(2), result.RetryAfter);
        handler.Status = HttpStatusCode.Redirect;
        Assert.Equal(RunStatus.Failed, (await ImportAsync()).Status);
        using var db = CreateDbContext();
        Assert.Empty(db.Jobs);
    }

    [Fact]
    public async Task ListingFailureRollsBackCompaniesAndJobs()
    {
        using var db = CreateDbContext();
        db.Database.ExecuteSqlRaw("""
            CREATE TRIGGER Fail BEFORE INSERT ON Listings
            BEGIN SELECT RAISE(ABORT, 'test'); END;
            """);
        await Assert.ThrowsAsync<DbUpdateException>(() => ImportAsync());
        Assert.Empty(db.Jobs);
        Assert.Empty(db.Companies);
    }
}
