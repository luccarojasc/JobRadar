using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobRadar.Api.Features.Resumes;
using JobRadar.Api.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Xunit;

public class ResumeReviewTests
{
    private const string Skills = "% JR:skills\r\n\\item CSS\r\n% JR:next\r\n\\item PostgreSQL\r\n% JR:next\r\n\\item IPv6\r\n% JR:end\r\n";

    [Fact]
    public void MovesWholeBlocksAndPreservesProtectedContentAndLineEndings()
    {
        const string prefix = "\\section{Engineer}\r\n% JR:experience\r\n";
        const string a = "Role A (2022)\r\nHandled 30 tickets.\r\n";
        const string b = "Role B (2021)\r\nMaintained PostgreSQL.\r\n";
        const string separator = "% JR:next\r\n";
        const string suffix = "% JR:end\r\nThesis, projects, certification 2020.\r\n";
        var original = prefix + a + separator + b + suffix + Skills;
        var review = ResumeReview.Build(original, "Postgres and COBOL. \\input{other}", true)!;
        Assert.Equal(prefix + b + separator + a + suffix +
            "% JR:skills\r\n\\item PostgreSQL\r\n% JR:next\r\n\\item IPv6\r\n% JR:end\r\n", review.Latex);
        Assert.Equal(new[] { 2, 1 }, review.Changes[0].Order);
        Assert.Equal(new[] { 1 }, review.Changes[1].Omitted);
        Assert.Contains("\\item CSS", ResumeReview.Build(original, "Postgres", false)!.Latex);
        Assert.Equal(original, ResumeReview.Build(original, "COBOL", true)!.Latex);
    }

    [Fact]
    public void ExpandsOnlyReviewedStandaloneLabels()
    {
        const string input = "% JR:skills\n\\item JS\n% JR:end\n% JR:experience\n\\item JS\n% JR:end";
        const string expected = "% JR:skills\n\\item JavaScript\n% JR:end\n% JR:experience\n\\item JS\n% JR:end";
        Assert.Equal(expected, ResumeReview.Build(input, "JavaScript and Python", false)!.Latex);
        Assert.Equal(input, ResumeReview.Build(input, "Python", false)!.Latex);
    }

    [Theory]
    [InlineData("summary")]
    [InlineData("keywords")]
    public void PrioritizesExistingTermsWithoutAddingClaims(string section)
    {
        var prefix = "% JR:" + section + "\n";
        var review = ResumeReview.Build(prefix + "Linux\n% JR:next\nSQL\n% JR:end", "SQL and Java", true)!;
        Assert.Equal(prefix + "SQL\n% JR:next\nLinux\n% JR:end", review.Latex);
    }

    [Theory]
    [InlineData("% JR:next")]
    [InlineData("% JR:skills\nSomething")]
    [InlineData("% JR:summary\n% JR:skills\nText\n% JR:end")]
    [InlineData("% JR:skills\n% JR:next\nText\n% JR:end")]
    [InlineData("% JR:projects\nText\n% JR:end")]
    public void RejectsInvalidSections(string input) => Assert.Null(ResumeReview.Build(input, "Text", true));

    [Fact]
    public async Task ReviewReadsLatestBaseWithoutChangingItOrApplying()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            await using var app = Program.CreateApp([], dataDirectory: directory.FullName);
            await Program.MigrateAsync(app);
            await app.StartAsync();
            using var http = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            using var job = await http.PostAsJsonAsync("/api/manual", new { title = "Analyst", description = "Postgres" });
            var jobId = (await job.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
            Task<HttpResponseMessage> Review(string language) => http.PostAsJsonAsync("/api/resumes/review",
                new { jobId, area = "Data", language, focusSkills = true, latex = "Injected" });
            var draft = new ResumeEndpoints.Draft("Data", "en", Skills, null);
            using var saved = await http.PutAsJsonAsync("/api/resumes", draft);
            var revision = (await saved.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("revision").GetString();
            Assert.Equal(HttpStatusCode.Conflict, (await Review("pt")).StatusCode);
            var first = await (await Review("en")).Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(Skills, first.GetProperty("original").GetString());
            Assert.DoesNotContain("CSS", first.GetProperty("latex").GetString());
            using var current = await http.PostAsJsonAsync("/api/resumes/select", new { area = "Data", language = "en" });
            Assert.Equal(Skills, (await current.Content.ReadFromJsonAsync<ResumeEndpoints.Draft>())!.Latex);
            (await http.PutAsJsonAsync("/api/resumes", draft with { Revision = revision, Latex = "New base" })).EnsureSuccessStatusCode();
            var second = await (await Review("en")).Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("New base", second.GetProperty("latex").GetString());
            await using var db = await app.Services.GetRequiredService<IDbContextFactory<JobRadarDb>>().CreateDbContextAsync();
            Assert.Empty(await db.Applications.ToListAsync());
            var row = await db.Jobs.SingleAsync();
            row.ClosedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            Assert.Equal(HttpStatusCode.NotFound, (await Review("en")).StatusCode);
        }
        finally { directory.Delete(true); }
    }
}
