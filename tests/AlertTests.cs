using JobRadar.Api.Features.Alerts;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public class AlertTests
{
    [Theory]
    [InlineData("alerts@jobs.linkedin.com", "New jobs for you", AlertSource.LinkedIn)]
    [InlineData("updates@gupy.io", "Vagas recomendadas", AlertSource.Gupy)]
    [InlineData("alerts@indeedmail.com", "Job alert", AlertSource.Indeed)]
    [InlineData("alerts@linkedin.com.example.invalid", "Vagas", null)]
    [InlineData("alerts@notgupy.io", "Vagas", null)]
    [InlineData("alerts@indeed.com", "Entrevista para vaga", null)]
    [InlineData("alerts@linkedin.com", "Re: New jobs", null)]
    public void RequireProviderAndSubject(string from, string subject, AlertSource? expected)
    {
        Assert.Equal(expected, AlertParser.Identify(from, from, subject));
        Assert.Null(AlertParser.Identify(from, "other@example.invalid", subject));
    }

    [Fact]
    public void MultipleCardsStripTrackingAndRetainOnlyJobFields()
    {
        var rows = AlertParser.Parse(AlertSource.LinkedIn, "HTML", """
            <article><a href="https://www.linkedin.com/comm/jobs/view/123?token=private">
            <b>Design &amp; UX</b></a><span class="company">Example</span><span class="location">City</span></article>
            <a href="https://br.linkedin.com/jobs/view/example-123">Duplicate</a>
            <a href="https://linkedin.com/jobs/view/234">Developer</a>
            <img src="https://example.invalid/pixel">
            """);
        Assert.Equal(2, rows.Count);
        Assert.Equal(new Opening(AlertSource.LinkedIn, "123", "https://www.linkedin.com/jobs/view/123",
            "Design & UX", "Example", "City"), rows[0]);
        Assert.Null(rows[1].Company);
    }

    [Fact]
    public void IndeedRetainsOnlyJobKey()
    {
        var result = Assert.Single(AlertParser.Parse(AlertSource.Indeed, "text",
            "Analyst | Example | Remote\nhttps://br.indeed.com/rc/clk?src=x&jk=1234567890ABCDEF&session=y"));
        Assert.Equal("https://br.indeed.com/viewjob?jk=1234567890abcdef", result.Url);
        Assert.Equal("Remote", result.Location);
    }

    [Theory]
    [InlineData("https://www.linkedin.com/jobs/view/11")]
    [InlineData("https://example.gupy.io.fake.invalid/jobs/123")]
    [InlineData("https://source@example.gupy.io/jobs/123")]
    [InlineData("http://example.gupy.io/jobs/123")]
    [InlineData("https://example.gupy.io/forward?url=abc")]
    public void SkipUnsafeAndMismatchedLinks(string link) =>
        Assert.Empty(AlertParser.Parse(AlertSource.Gupy, "text", "Design\n" + link));

    [Fact]
    public async Task ReplayingAlertsDoesNotCloseMissingJobsOrRestoreDiscardedData()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            await using var app = Program.CreateApp([], dataDirectory: directory.FullName);
            await Program.MigrateAsync(app);
            var store = app.Services.GetRequiredService<AlertStore>();
            var rows = AlertParser.Parse(AlertSource.Gupy, "text", """
                Design | Example | City
                https://example.gupy.io/jobs/123?tracking=x
                Engineer
                https://another.gupy.io/jobs/123
                """);
            Assert.Equal(2, await store.Import(rows.Concat(rows), default));
            await using var scope = app.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<JobRadarDb>();
            var job = await db.Jobs.SingleAsync(j => j.Title == "Design");
            job.DiscardedAt = DateTime.UtcNow.AddMinutes(-1);
            job.ApplyUrl = null;
            await db.SaveChangesAsync();
            Assert.Equal(0, await store.Import(rows.Take(1), default));
            db.ChangeTracker.Clear();
            Assert.Equal(2, await db.Jobs.CountAsync());
            Assert.Equal(2, await db.Listings.CountAsync(l => l.ClosedAt == null));
            Assert.Null((await db.Jobs.SingleAsync(j => j.DiscardedAt != null)).ApplyUrl);
            Assert.Empty(db.Applications);
        }
        finally { directory.Delete(true); }
    }
}
