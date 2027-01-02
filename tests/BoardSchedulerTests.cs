using JobRadar.Api.Features.Collection;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

public sealed class BoardSchedulerTests : IDbContextFactory<JobRadarDb>, IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory();
    private readonly Clock clock = new();
    private readonly Collector first = new(Provider.Greenhouse);
    private readonly Collector other = new(Provider.Lever);
    private static readonly Board A = new(Provider.Greenhouse, "one");
    private static readonly Board B = new(Provider.Greenhouse, "two");
    private static readonly Board C = new(Provider.Lever, "three");

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Collector(Provider provider) : IBoardCollector
    {
        public Provider Provider => provider;
        public List<(Board Board, string? Cursor)> Calls { get; } = [];
        public Func<Task<CollectionResult>> Response = () =>
            Task.FromResult(new CollectionResult(RunStatus.Complete, true, "next"));

        public Task<CollectionResult> CollectAsync(Board board, string? cursor, CancellationToken cancellation)
        {
            Calls.Add((board, cursor));
            return Response();
        }
    }

    public BoardSchedulerTests()
    {
        using var db = CreateDbContext();
        db.Database.Migrate();
    }

    public JobRadarDb CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<JobRadarDb>();
        JobRadarDb.Configure(options, Path.Combine(root.FullName, "test.db"));
        return new(options.Options);
    }

    public void Dispose() => root.Delete(true);

    private BoardScheduler Scheduler(params Board[] boards) => new(new(boards), [first, other], this, clock);

    private Source Read(Board board)
    {
        using var db = CreateDbContext();
        return db.Sources.Single(s => s.SourceKey == board.Key);
    }

    [Fact]
    public async Task StaggersDiscoveryAndSkipsUnsupportedProviders()
    {
        var scheduler = Scheduler(A, A, C, new(Provider.Ashby, "missing"));
        await scheduler.RunDueAsync(default);
        Assert.Single(first.Calls);
        Assert.Empty(other.Calls);
        clock.Now = clock.Now.AddMinutes(1);
        await scheduler.RunDueAsync(default);
        Assert.Single(other.Calls);
        using var db = CreateDbContext();
        Assert.Equal(2, db.Sources.Count());
    }

    [Fact]
    public async Task UnmatchedProbeDoesNotEnrollAnEmployer()
    {
        first.Response = () => Task.FromResult(new CollectionResult(RunStatus.Complete));
        await Scheduler(A).RunDueAsync(default);
        clock.Now = clock.Now.AddDays(1);
        await Scheduler(A).RunDueAsync(default);
        Assert.Single(first.Calls);
        Assert.False(Read(A).Enabled);
        Assert.Null(Read(A).NextRunAt);
    }

    [Fact]
    public async Task CatchesUpOnceAndKeepsMonitoringAfterAnEmptyRun()
    {
        await Scheduler(A).RunDueAsync(default);
        Assert.Equal(clock.Now.UtcDateTime.AddHours(6), Read(A).NextRunAt);
        first.Response = () => Task.FromResult(new CollectionResult(RunStatus.Complete));
        clock.Now = clock.Now.AddDays(3);
        await Scheduler(A).RunDueAsync(default);
        await Scheduler(A).RunDueAsync(default);
        Assert.Equal(2, first.Calls.Count);
        Assert.Equal("next", first.Calls.Last().Cursor);
        Assert.True(Read(A).Enabled);
    }

    [Fact]
    public async Task PartialAndFailedRunsKeepCursorAndDoNotBlockOtherProviders()
    {
        await Scheduler(A).RunDueAsync(default);
        var completed = Read(A).LastSuccessAt;
        clock.Now = clock.Now.AddHours(6);
        first.Response = () => Task.FromResult(new CollectionResult(RunStatus.Partial, true, "ignored"));
        await Scheduler(A).RunDueAsync(default);
        Assert.Equal("Partial", Read(A).LastErrorCode);
        clock.Now = clock.Now.AddMinutes(15);
        first.Response = () => throw new HttpRequestException("synthetic");
        await Scheduler(A, C).RunDueAsync(default);
        Assert.Single(other.Calls);
        Assert.Equal("Failed", Read(A).LastErrorCode);
        Assert.Equal("next", Read(A).Cursor);
        Assert.Equal(completed, Read(A).LastSuccessAt);
        Assert.Equal(clock.Now.UtcDateTime.AddHours(6), Read(A).NextRunAt);
    }

    [Fact]
    public async Task RateLimitSurvivesRestartAcrossBoards()
    {
        first.Response = () => Task.FromResult(new CollectionResult(RunStatus.RateLimited,
            RetryAfter: TimeSpan.FromHours(8)));
        await Scheduler(A, B).RunDueAsync(default);
        clock.Now = clock.Now.AddHours(7);
        await Scheduler(A, B).RunDueAsync(default);
        Assert.Single(first.Calls);
        Assert.Equal(Read(A).NextRunAt, Read(B).NextRunAt);
        Assert.Null(Read(A).LastSuccessAt);
        clock.Now = clock.Now.AddHours(1);
        await Scheduler(A, B).RunDueAsync(default);
        Assert.Equal(B, first.Calls.Last().Board);
    }

    [Fact]
    public async Task OverlappingTicksShareOneAttempt()
    {
        var pending = new TaskCompletionSource<CollectionResult>();
        first.Response = () => pending.Task;
        var scheduler = Scheduler(A);
        var run = scheduler.RunDueAsync(default);
        await scheduler.RunDueAsync(default).WaitAsync(TimeSpan.FromSeconds(5));
        pending.SetResult(new(RunStatus.Complete));
        await run;
        Assert.Single(first.Calls);
    }

    [Fact]
    public async Task ProductionDiscoveryWaitsForAreas()
    {
        await new BoardScheduler(BoardCatalog.Seeds, [first], this, clock).RunDueAsync(default);
        using var db = CreateDbContext();
        Assert.Empty(db.Sources);
        Assert.Empty(first.Calls);
    }

    private void Lead(string name, string kind = "MailAlert")
    {
        using var db = CreateDbContext();
        var company = new Company { Name = name };
        var source = new Source { SourceKey = Guid.NewGuid().ToString(), Kind = kind };
        db.AddRange(company, source);
        db.SaveChanges();
        var job = new Job { CompanyId = company.Id, Title = "Developer", FirstSeenAt = clock.Now.UtcDateTime };
        db.Jobs.Add(job);
        db.SaveChanges();
        db.Listings.Add(new Listing { SourceId = source.Id, JobId = job.Id, ExternalKey = "1",
            FirstSeenAt = clock.Now.UtcDateTime, LastSeenAt = clock.Now.UtcDateTime });
        db.SaveChanges();
    }

    [Fact]
    public async Task OnlyVerifiedAlertNamesTriggerIndependentChecks()
    {
        Lead("Cloudflare", "Manual");
        Lead("Wildlife Studios Example");
        Lead("Unknown");
        Lead("BREX");
        Lead("Brex");
        var board = new Board(Provider.Greenhouse, "brex");
        first.Response = () => Task.FromResult(new CollectionResult(RunStatus.Partial, true));
        await Scheduler().RunDueAsync(default);
        Assert.Equal(board, Assert.Single(first.Calls).Board);
        Assert.Null(Read(board).LastSuccessAt);
        first.Response = () => Task.FromResult(new CollectionResult(RunStatus.Complete, true));
        clock.Now = clock.Now.AddMinutes(15);
        await Scheduler().RunDueAsync(default);
        Assert.Equal(clock.Now.UtcDateTime.AddHours(12), Read(board).NextRunAt);
        using (var db = CreateDbContext()) db.Listings.ExecuteDelete();
        clock.Now = clock.Now.AddHours(6);
        await Scheduler().RunDueAsync(default);
        Assert.Equal(2, first.Calls.Count);
        clock.Now = clock.Now.AddHours(6);
        await Scheduler().RunDueAsync(default);
        Assert.Equal(3, first.Calls.Count);
    }

    [Fact]
    public async Task NewAlertHonorsProviderBackoffAndCannotEnrollWithoutMatch()
    {
        first.Response = () => Task.FromResult(new CollectionResult(RunStatus.RateLimited,
            RetryAfter: TimeSpan.FromHours(2)));
        await Scheduler(A).RunDueAsync(default);
        Lead("Wildlife Studios");
        first.Response = () => Task.FromResult(new CollectionResult(RunStatus.Complete));
        await Scheduler().RunDueAsync(default);
        Assert.Single(first.Calls);
        clock.Now = clock.Now.AddHours(2);
        await Scheduler().RunDueAsync(default);
        Assert.False(Read(new(Provider.Greenhouse, "wildlifestudios")).Enabled);
        clock.Now = clock.Now.AddDays(1);
        await Scheduler().RunDueAsync(default);
        Assert.Equal(2, first.Calls.Count);
    }
}
