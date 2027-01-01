using JobRadar.Api.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

public sealed class PersistenceTests : IDbContextFactory<JobRadarDb>, IDisposable
{
    private static readonly DateTime Start = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory();
    private readonly JobStore store;

    public JobRadarDb CreateDbContext()
    {
        var builder = new DbContextOptionsBuilder<JobRadarDb>();
        JobRadarDb.Configure(builder, Path.Combine(directory.FullName, "test.db"));
        return new(builder.Options);
    }

    public void Dispose() => directory.Delete(true);

    public PersistenceTests()
    {
        store = new(this);
        using var db = CreateDbContext();
        db.Database.Migrate();
        db.Companies.AddRange(new Company { Id = 1, Name = "Example" }, new Company { Id = 2, Name = "Other" });
        db.Sources.AddRange(new Source { Id = 1, SourceKey = "one", Kind = "Board" },
            new Source { Id = 2, SourceKey = "two", Kind = "Board" });
        db.Jobs.Add(Cycle(1));
        db.SaveChanges();
    }

    private static Job Cycle(int id, int? previous = null) => new()
    {
        Id = id, CompanyId = 1, Title = "Example", FirstSeenAt = Start, PreviousJobId = previous
    };

    private static Listing ListingFor(int job, int source) => new()
    {
        JobId = job, SourceId = source, ExternalKey = "posting", FirstSeenAt = Start, LastSeenAt = Start
    };

    [Fact]
    public void ReopeningIsIdempotent()
    {
        using var db = CreateDbContext();
        db.Database.Migrate();
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Empty(db.Database.GetPendingMigrations());
        Assert.Equal(11, db.Model.GetEntityTypes().Count());
        Assert.Equal(DateTimeKind.Utc, db.Jobs.Single().FirstSeenAt.Kind);
        Assert.Equal(1, db.Database.SqlQueryRaw<int>("PRAGMA foreign_keys").ToList().Single());
    }

    [Theory]
    [InlineData("INSERT INTO Applications(JobId) VALUES(99)")]
    [InlineData("INSERT INTO Sources(SourceKey,Kind,Enabled) VALUES('one','Board',1)")]
    [InlineData("INSERT INTO Skills VALUES('key','category','name',6)")]
    [InlineData("INSERT INTO Skills VALUES('key','category','name',-1)")]
    [InlineData("INSERT INTO Preferences VALUES(1,'Light',15,'Month','{{}}','{{}}','{{}}','UTC')")]
    [InlineData("INSERT INTO Preferences VALUES(2,'Light',10,'Month','{{}}','{{}}','{{}}','UTC')")]
    [InlineData("INSERT INTO Profile VALUES(2,'{{}}','[]','[]','[]','[]','[]','{{}}')")]
    [InlineData("INSERT INTO Profile VALUES(1,'[]','[]','[]','[]','[]','[]','{{}}')")]
    [InlineData("UPDATE Jobs SET RequirementsJson='invalid'")]
    [InlineData("UPDATE Jobs SET Currency='USD', GrossMonthlyBrlMinCents=10")]
    [InlineData("UPDATE Jobs SET TechnicalPercent=101")]
    [InlineData("INSERT INTO Applications(JobId,FirstReplyAt) VALUES(1,'2025-01-01')")]
    [InlineData("INSERT INTO Applications(JobId,SubmittedAt,FirstReplyAt) VALUES(1,'2025-02-01','2025-01-31')")]
    public void InvalidRowsAreRejected(string sql)
    {
        using var db = CreateDbContext();
        var error = Assert.Throws<SqliteException>(() => db.Database.ExecuteSqlRaw(sql));
        Assert.Equal(19, error.SqliteErrorCode);
    }

    [Fact]
    public void ListingIdentityIsScopedToSourceAndOpenCycle()
    {
        using var db = CreateDbContext();
        db.Listings.AddRange(ListingFor(1, 1), ListingFor(1, 2));
        db.Jobs.Add(Cycle(2, 1));
        db.SaveChanges();
        db.Listings.Add(ListingFor(2, 1));
        Assert.Throws<DbUpdateException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        db.Listings.Single(l => l.SourceId == 1).ClosedAt = Start;
        db.SaveChanges();
        db.Listings.Add(ListingFor(2, 1));
        db.SaveChanges();
        Assert.Equal(2, db.Listings.Count(l => l.ClosedAt == null));
    }

    [Fact]
    public void RejectsLoopsAndCrossCompanyReferences()
    {
        using var db = CreateDbContext();
        db.Jobs.Add(Cycle(2, 1));
        db.SaveChanges();
        Assert.Throws<SqliteException>(() => db.Database.ExecuteSqlRaw("UPDATE Jobs SET PreviousJobId=2 WHERE Id=1"));
        Assert.Throws<SqliteException>(() => db.Database.ExecuteSqlRaw("UPDATE Jobs SET CompanyId=2 WHERE Id=2"));
        Assert.Throws<SqliteException>(() => db.Database.ExecuteSqlRaw("UPDATE Jobs SET CompanyId=2 WHERE Id=1"));
    }

    [Fact]
    public async Task SubmissionIsAtomicAndIdempotent()
    {
        await store.TrackAsync(1, Start);
        using var db = CreateDbContext();
        Assert.Null(db.Applications.AsNoTracking().Single().SubmittedAt);
        await Assert.ThrowsAsync<DbUpdateException>(() => store.TrackAsync(1, Start));
        Assert.Equal(Start, await store.ConfirmAsync(1, Start));
        Assert.Equal(Start, await store.ConfirmAsync(1, Start.AddDays(1)));
        db.StageChanges.Add(new StageChange { JobId = 1, Stage = Stage.TechnicalTest, AtUtc = Start.AddHours(1) });
        db.SaveChanges();
        Assert.Equal(new[] { Stage.Saved, Stage.Submitted, Stage.TechnicalTest },
            db.StageChanges.OrderBy(s => s.Id).Select(s => s.Stage).ToArray());
        Assert.Throws<SqliteException>(() => db.Database.ExecuteSqlRaw("UPDATE Applications SET FirstReplyAt='2024-01-01'"));
        Assert.Throws<SqliteException>(() => db.Database.ExecuteSqlRaw("UPDATE StageChanges SET Stage='Ready'"));
        Assert.Throws<SqliteException>(() => db.Database.ExecuteSqlRaw("DELETE FROM StageChanges"));
    }

    [Fact]
    public async Task FailedStageInsertRollsBackSubmission()
    {
        await store.TrackAsync(1, Start);
        using var db = CreateDbContext();
        db.Database.ExecuteSqlRaw("""
            CREATE TRIGGER FailInsert BEFORE INSERT ON StageChanges
            BEGIN SELECT RAISE(ABORT, 'test'); END;
            """);
        await Assert.ThrowsAsync<DbUpdateException>(() => store.ConfirmAsync(1, Start));
        Assert.Null(db.Applications.Single().SubmittedAt);
        Assert.Single(db.StageChanges);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DiscardRespectsUndoWindow(bool undo)
    {
        using var db = CreateDbContext();
        var job = db.Jobs.Single();
        job.Description = "Example";
        job.DiscardedAt = Start;
        job.Note = "Keep";
        job.BreakdownJson = "{}";
        var listing = ListingFor(1, 1);
        listing.OriginalUrl = "https://example.org/job";
        db.Listings.Add(listing);
        db.SaveChanges();
        await store.CleanAsync(Start.AddSeconds(10).AddTicks(-1));
        db.Entry(job).Reload();
        Assert.NotNull(job.Description);
        if (undo)
        {
            job.DiscardedAt = null;
            db.SaveChanges();
        }
        await store.CleanAsync(Start.AddSeconds(10));
        db.Entry(job).Reload();
        Assert.Equal(undo, job.Description != null);
        Assert.Equal(undo, job.BreakdownJson != null);
        Assert.Equal("Keep", job.Note);
        db.Entry(listing).Reload();
        Assert.Equal("posting", listing.ExternalKey);
        Assert.Equal(undo, listing.OriginalUrl != null);
    }

    [Fact]
    public async Task ExpiryRelinksSurvivorsAndRemovesOnlyExpiredDependencies()
    {
        using var db = CreateDbContext();
        for (var id = 2; id <= 4; id++)
        {
            db.Jobs.Add(Cycle(id, id - 1));
            db.SaveChanges();
        }
        db.Jobs.Where(j => j.Id < 4).ExecuteUpdate(s => s.SetProperty(j => j.ClosedAt, Start));
        var listing = ListingFor(2, 1);
        listing.ClosedAt = Start;
        db.Listings.Add(listing);
        db.SaveChanges();
        db.ChangeTracker.Clear();
        await store.TrackAsync(1, Start);
        await store.ConfirmAsync(1, Start);
        await store.TrackAsync(2, Start);
        await store.CleanAsync(Start.AddDays(30).AddTicks(-1));
        Assert.Equal(4, db.Jobs.Count());
        await store.CleanAsync(Start.AddDays(30));
        Assert.Equal(2, db.Jobs.Count());
        Assert.Equal(1, db.Jobs.Single(j => j.Id == 4).PreviousJobId);
        Assert.Equal(Start, db.Applications.Single().SubmittedAt);
        Assert.Equal(2, db.StageChanges.Count());
        Assert.Empty(db.Listings);
        Assert.Equal(2, db.Sources.Count());
        Assert.Equal(2, db.Companies.Count());
    }

    [Fact]
    public async Task IdentityMigrationPreservesEarlierListings()
    {
        var builder = new DbContextOptionsBuilder<JobRadarDb>();
        JobRadarDb.Configure(builder, Path.Combine(directory.FullName, "upgrade.db"));
        await using var db = new JobRadarDb(builder.Options);
        await db.Database.MigrateAsync("20270101151118_Initial");
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO Companies(Id, Name) VALUES(1, 'Example');
            INSERT INTO Sources(Id, SourceKey, Kind, Enabled) VALUES(1, 'example', 'Lever', 1);
            INSERT INTO Jobs(Id, CompanyId, Title, FirstSeenAt, Note)
                VALUES(1, 1, 'Role', '2025-01-01', 'Keep');
            INSERT INTO Listings(JobId, SourceId, ExternalKey, FirstSeenAt, LastSeenAt)
                VALUES(1, 1, 'original', '2025-01-01', '2025-01-01');
            """);
        await db.Database.MigrateAsync();
        var listing = await db.Listings.SingleAsync();
        Assert.Equal("original", listing.ExternalKey);
        Assert.Null(listing.RequisitionKey);
        Assert.Equal("Keep", (await db.Jobs.SingleAsync()).Note);
    }
}
