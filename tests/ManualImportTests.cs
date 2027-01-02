using System.Net;
using System.Net.Http.Json;
using JobRadar.Api.Features.Collection;
using JobRadar.Api.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public class ManualImportTests
{
    private const string Id = "12345678-1234-1234-1234-123456789abc";
    private const string Ashby = "https://jobs.ashbyhq.com/example/" + Id;
    private const string Lever = "https://jobs.lever.co/example/" + Id;
    private const string Greenhouse = "https://job-boards.greenhouse.io/example/jobs/123";

    private sealed class Stub : HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            object result = request.RequestUri!.AbsoluteUri switch
            {
                "https://boards-api.greenhouse.io/v1/boards/example/jobs/123" =>
                    new { id = 123, title = "Analyst", content = "<p>SQL</p>" },
                "https://api.lever.co/v0/postings/example/" + Id + "?mode=json" =>
                    new { id = Id, text = "Analyst", descriptionPlain = "SQL" },
                "https://api.ashbyhq.com/posting-api/job-board/example" =>
                    new { jobs = new[] { new { id = Id, title = "Analyst", jobUrl = Ashby, isListed = true, descriptionPlain = "SQL" } } },
                _ => throw new InvalidOperationException()
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(result) });
        }
    }

    [Theory]
    [InlineData(Greenhouse)]
    [InlineData(Lever)]
    [InlineData(Ashby)]
    public async Task ImportsOnlyOnePostingFromFixedApi(string link)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            await using var app = Program.CreateApp([], dataDirectory: directory.FullName);
            await Program.MigrateAsync(app);
            var factory = app.Services.GetRequiredService<IDbContextFactory<JobRadarDb>>();
            var stub = new Stub();
            using var http = new HttpClient(stub);
            var service = new ManualImport(http, factory, TimeProvider.System);
            await service.Run(new(link + "?tracking=abc#test", null, null, null), default);
            var duplicate = await service.Run(new(link, "SQL", null, null), default);
            Assert.Equal(409, Assert.IsAssignableFrom<IStatusCodeHttpResult>(duplicate).StatusCode);
            Assert.Equal(1, stub.Calls);
            await using var db = await factory.CreateDbContextAsync();
            var job = await db.Jobs.SingleAsync();
            Assert.Equal("SQL", job.Description);
            Assert.Equal(link, job.ApplyUrl);
            Assert.Equal(link, (await db.Listings.SingleAsync()).OriginalUrl);
            Assert.False((await db.Sources.SingleAsync()).Enabled);
            Assert.Empty(await db.Applications.ToListAsync());
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public async Task PasteWorksOfflineAndRejectsUnrecognizedLinks()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            await using var app = Program.CreateApp([], dataDirectory: directory.FullName);
            await Program.MigrateAsync(app);
            await app.StartAsync();
            using var http = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            foreach (var url in new[] { "", "http://localhost/a", "https://jobs.lever.co.example.org/example/" + Id,
                "https://user@boards.greenhouse.io/example/jobs/123", "https://jobs.ashbyhq.com/example/" })
                Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync("/api/manual", new { url })).StatusCode);
            (await http.PostAsJsonAsync("/api/manual", new { description = "Analyst\r\nSQL" })).EnsureSuccessStatusCode();
            Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsJsonAsync("/api/manual",
                new { description = "Analyst\nSQL" })).StatusCode);
            await using var db = await app.Services.GetRequiredService<IDbContextFactory<JobRadarDb>>().CreateDbContextAsync();
            var job = await db.Jobs.SingleAsync();
            Assert.Equal("Analyst", job.Title);
            Assert.Null(job.ApplyUrl);
            Assert.Empty(await db.Applications.ToListAsync());
        }
        finally { directory.Delete(true); }
    }
}
