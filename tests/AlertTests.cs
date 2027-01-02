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
    [InlineData("alert@jobs.glassdoor.com", "Job matches", AlertSource.Glassdoor)]
    [InlineData("alert@glassdoor.com.br", "Novos empregos", AlertSource.Glassdoor)]
    [InlineData("alert@news.vagas.com.br", "Oportunidades para você", AlertSource.Vagas)]
    [InlineData("alert@wellfound.com", "Recommended jobs", AlertSource.Wellfound)]
    [InlineData("alert@wellfound.com.example.invalid", "Jobs", null)]
    [InlineData("alert@vagas.com.br", "Entrevista para vaga", null)]
    [InlineData("alerts@linkedin.com.example.invalid", "Vagas", null)]
    [InlineData("alerts@notgupy.io", "Vagas", null)]
    [InlineData("alerts@indeed.com", "Entrevista para vaga", null)]
    [InlineData("alerts@linkedin.com", "Re: New jobs", null)]
    public void RequireProviderAndSubject(string from, string subject, AlertSource? expected)
    {
        Assert.Equal(expected, AlertParser.Identify(from, from, subject));
        Assert.Null(AlertParser.Identify(from, "other@example.invalid", subject));
    }

    [Theory]
    [InlineData(AlertSource.Glassdoor, "https://www.glassdoor.com.br/job-listing/design_JV_X.htm?src=mail&jl=123#x",
        "https://www.glassdoor.com.br/job-listing/design_JV_X.htm?jl=123")]
    [InlineData(AlertSource.Glassdoor, "https://www.glassdoor.com/partner/jobListing.htm?jobListingId=123&token=x",
        "https://www.glassdoor.com/partner/jobListing.htm?jobListingId=123")]
    [InlineData(AlertSource.Vagas, "https://vagas.com.br/vagas/v123/design?source=mail",
        "https://www.vagas.com.br/vagas/v123/design")]
    [InlineData(AlertSource.Vagas, "https://www.vagas.com.br/v123#x", "https://www.vagas.com.br/v123")]
    [InlineData(AlertSource.Wellfound, "https://www.wellfound.com/jobs/123-design?source=x",
        "https://wellfound.com/jobs/123-design")]
    [InlineData(AlertSource.Wellfound, "https://wellfound.com/company/example/jobs/123-design?src=x",
        "https://wellfound.com/company/example/jobs/123-design")]
    public void BothFormatsKeepDirectJobIdentity(AlertSource source, string link, string clean)
    {
        var text = AlertParser.Parse(source, "text", $"Design | Example | City\n{link}");
        var html = AlertParser.Parse(source, "html",
            $"<a href='{System.Net.WebUtility.HtmlEncode(link)}'>Design | Example | City</a>");
        var expected = new Opening(source, "123", clean, "Design", "Example", "City");
        Assert.Equal(expected, Assert.Single(text));
        Assert.Equal(expected, Assert.Single(html));
    }

    [Theory]
    [InlineData(AlertSource.Glassdoor, "https://www.glassdoor.com/job-listing/a.htm?jl=123&jobListingId=456")]
    [InlineData(AlertSource.Glassdoor, "https://www.glassdoor.com/job-listing/a.htm?jl=123&jl=456")]
    [InlineData(AlertSource.Glassdoor, "https://www.glassdoor.com/redirect?jl=123")]
    [InlineData(AlertSource.Glassdoor, "https://www.glassdoor.com/job-listing/example.htm")]
    [InlineData(AlertSource.Vagas, "https://www.vagas.com.br.example.invalid/v123")]
    [InlineData(AlertSource.Vagas, "https://www.vagas.com.br/vagas/analista")]
    [InlineData(AlertSource.Wellfound, "https://wellfound.com/jobs/search")]
    [InlineData(AlertSource.Wellfound, "https://www.vagas.com.br/v123")]
    public void RejectAmbiguousAndNonJobLinks(AlertSource source, string link) =>
        Assert.Empty(AlertParser.Parse(source, "text", "Example\n" + link));

    [Fact]
    public async Task ReplayUsesSeparateProviderKeysEvenForTheSameNumber()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            await using var app = Program.CreateApp([], dataDirectory: directory.FullName);
            await Program.MigrateAsync(app);
            var store = app.Services.GetRequiredService<AlertStore>();
            var first = AlertParser.Parse(AlertSource.LinkedIn, "text", "Design https://linkedin.com/jobs/view/123");
            Assert.Equal(1, await store.Import(first, default));
            var expanded = first
                .Concat(AlertParser.Parse(AlertSource.Glassdoor, "text", "Design https://www.glassdoor.com/job-listing/a.htm?jl=123"))
                .Concat(AlertParser.Parse(AlertSource.Vagas, "text", "Design https://vagas.com.br/v123"))
                .Concat(AlertParser.Parse(AlertSource.Wellfound, "text", "Design https://wellfound.com/jobs/123-design"));
            Assert.Equal(3, await store.Import(expanded, default));
            Assert.Equal(0, await store.Import(expanded, default));
            Assert.Equal(0, await store.Import(AlertParser.Parse(AlertSource.Vagas, "text",
                "Design https://www.vagas.com.br/vagas/v123/design"), default));
            await using var scope = app.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<JobRadarDb>();
            Assert.Equal(4, await db.Listings.CountAsync());
            Assert.Equal(4, await db.Sources.CountAsync());
        }
        finally { directory.Delete(true); }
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
