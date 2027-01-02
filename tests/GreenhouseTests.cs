using System.Net.Http.Json;
using JobRadar.Api.Features.Profiles;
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
        public string Identifier = "example";
        public HttpStatusCode Status = HttpStatusCode.OK;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal($"https://boards-api.greenhouse.io/v1/boards/{Identifier}/jobs?content=true",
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
        JobRadarDb.Configure(options, Path.Combine(root.FullName, "JobRadar.db"));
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

    private const string EmptyBoard = """{"meta":{"total":0},"jobs":[]}""";
    private const string SinglePosting = """
        {"meta":{"total":1},"jobs":[{"id":21,"internal_job_id":100,"title":"Developer"}]}
        """;

    [Fact]
    public async Task ClosesOnlyAfterTheLastSourceAndKeepsSubmission()
    {
        const string link = "https://jobs.lever.co/example/00000000-0000-0000-0000-000000000001";
        using var db = CreateDbContext();
        var other = new Source { SourceKey = "Lever:example", Kind = "Lever", Enabled = true };
        var company = new Company { Name = "Example" };
        db.AddRange(other, company);
        await db.SaveChangesAsync();
        var now = DateTime.UtcNow;
        var job = new Job { CompanyId = company.Id, FirstSeenAt = now, Title = "Developer", Note = "Keep" };
        db.Jobs.Add(job);
        await db.SaveChangesAsync();
        db.Listings.Add(new Listing { JobId = job.Id, SourceId = other.Id, ExternalKey = "one",
            OriginalUrl = link, FirstSeenAt = now, LastSeenAt = now });
        await db.SaveChangesAsync();
        var store = new JobStore(this);
        await store.TrackAsync(job.Id, now);
        await store.ConfirmAsync(job.Id, now);
        handler.Body = SinglePosting.Replace(":21,", $$""":21,"absolute_url":"{{link}}?ref=test",""");
        await ImportAsync();
        Assert.Single(db.Jobs);
        Assert.Equal(2, db.Listings.Count(l => l.JobId == job.Id && l.ClosedAt == null));
        handler.Body = EmptyBoard;
        await ImportAsync();
        db.Entry(job).Reload();
        Assert.Null(job.ClosedAt);
        Assert.Equal(other.Id, db.Listings.Single(l => l.ClosedAt == null).SourceId);
        Assert.Equal("Keep", job.Note);
        Assert.Equal(now, db.Applications.Single().SubmittedAt);
        Assert.Equal(2, db.StageChanges.Count());
    }

    [Fact]
    public async Task SameRequisitionSurvivesReplacementOfTheListing()
    {
        handler.Body = SinglePosting;
        await ImportAsync();
        handler.Body = SinglePosting.Replace(":21,", ":22,");
        await ImportAsync();
        using var db = CreateDbContext();
        Assert.Null(db.Jobs.Single().ClosedAt);
        Assert.NotNull(db.Listings.Single(l => l.ExternalKey == "21").ClosedAt);
        Assert.Null(db.Listings.Single(l => l.ExternalKey == "22").ClosedAt);
        Assert.EndsWith("/22", db.Jobs.Single().ApplyUrl);
    }

    [Fact]
    public async Task ReappearanceAloneDoesNotCreateANewCycle()
    {
        handler.Body = SinglePosting;
        await ImportAsync();
        handler.Body = EmptyBoard;
        await ImportAsync();
        using var db = CreateDbContext();
        var closed = db.Jobs.AsNoTracking().Single().ClosedAt;
        Assert.NotNull(closed);
        await ImportAsync();
        Assert.Equal(closed, db.Jobs.AsNoTracking().Single().ClosedAt);
        handler.Body = SinglePosting;
        await ImportAsync();
        Assert.Null(db.Jobs.Single().ClosedAt);
        Assert.Single(db.Listings, l => l.ClosedAt == null);
    }

    [Fact]
    public async Task DifferentRequisitionLinksNewCycleWithoutInheritingSubmission()
    {
        handler.Body = SinglePosting;
        await ImportAsync();
        using var db = CreateDbContext();
        var id = db.Jobs.Single().Id;
        var store = new JobStore(this);
        await store.TrackAsync(id, DateTime.UtcNow);
        await store.ConfirmAsync(id, DateTime.UtcNow);
        handler.Body = SinglePosting.Replace(":100,", ":200,");
        await ImportAsync();
        db.ChangeTracker.Clear();
        Assert.NotNull(db.Jobs.Single(j => j.Id == id).ClosedAt);
        Assert.Equal(id, db.Jobs.Single(j => j.ClosedAt == null).PreviousJobId);
        Assert.Equal(id, db.Applications.Single().JobId);
        Assert.Single(db.Listings, l => l.ClosedAt == null);
    }

    [Fact]
    public async Task FailedReplacementRollsBackClosure()
    {
        handler.Body = SinglePosting;
        await ImportAsync();
        using var db = CreateDbContext();
        db.Database.ExecuteSqlRaw("""
            CREATE TRIGGER RejectListing BEFORE INSERT ON Listings
            BEGIN SELECT RAISE(ABORT, 'test'); END;
            """);
        handler.Body = SinglePosting.Replace(":21,", ":22,");
        await Assert.ThrowsAsync<DbUpdateException>(() => ImportAsync());
        Assert.Null(db.Jobs.Single().ClosedAt);
        Assert.Null(db.Listings.Single().ClosedAt);
    }

    [Fact]
    public async Task ConflictingRequisitionsStaySeparateEvenWithTheSameLink()
    {
        handler.Body = """
            {"meta":{"total":2},"jobs":[
              {"id":1,"title":"Developer","internal_job_id":10,"absolute_url":"https://job-boards.greenhouse.io/example/jobs/1"},
              {"id":2,"title":"Developer","internal_job_id":20,"absolute_url":"https://job-boards.greenhouse.io/example/jobs/1"}]}
            """;
        await ImportAsync();
        using var db = CreateDbContext();
        Assert.Equal(2, db.Jobs.Count());
    }

    [Fact]
    public async Task SavedProfileScoresDiscoveryAndUpdatedDescriptions()
    {
        await using var app = Program.CreateApp([], dataDirectory: root.FullName);
        await app.StartAsync();
        using var local = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        var profile = new Editor(new(), new(), [], [], [], [], [],
            [new("Build", "Tools", 5)], new() { ["Desenvolvimento de software"] = 100 }, new(), new());
        (await local.PutAsJsonAsync("/api/profile", profile))
            .EnsureSuccessStatusCode();
        Assert.True((await ImportAsync()).HasEligibleOpening);
        using var db = CreateDbContext();
        var job = db.Jobs.Single(x => x.Location == "Remote");
        Assert.Equal(100m, job.TechnicalPercent);
        Assert.Contains("inferida", job.BreakdownJson);
        handler.Body = Snapshot.Replace("Build tools", "Maintain tools");
        await ImportAsync();
        db.Entry(job).Reload();
        Assert.Null(job.TechnicalPercent);
        Assert.NotNull(job.ScoredAt);
        await app.StopAsync();
    }

    [Theory]
    [InlineData("stripe", "https://stripe.com/jobs/search?gh_jid=21")]
    [InlineData("brex", "https://www.brex.com/careers/21?gh_jid=21")]
    public async Task CareerFeedRequiresAnExactCompanyLink(string identifier, string link)
    {
        handler.Identifier = identifier;
        var board = new Board(Provider.Greenhouse, identifier);
        using var db = CreateDbContext();
        db.Sources.Add(new Source { SourceKey = board.Key, Kind = "Greenhouse", Enabled = true });
        db.SaveChanges();
        var collector = new GreenhouseCollector(client, this, TimeProvider.System, new Match());
        handler.Body = $$"""
            {"meta":{"total":1},"jobs":[{"id":21,"title":"Developer","location":{"name":"Remote"},"absolute_url":"{{link}}"}]}
            """;
        Assert.True((await collector.CollectAsync(board, null, default)).HasEligibleOpening);
        Assert.Equal(link, db.Jobs.Single().ApplyUrl);
        handler.Body = handler.Body.Replace("jid=21", "jid=22");
        Assert.Equal(RunStatus.Partial, (await collector.CollectAsync(board, null, default)).Status);
        Assert.Null(db.Listings.Single().ClosedAt);
    }
}
