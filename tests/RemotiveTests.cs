using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobRadar.Api.Features.Aggregators;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public class RemotiveTests
{
    private const string Link = "https://remotive.com/remote-jobs/data/analyst-42";
    private const string Row = """
        {"id":42,"url":"https://remotive.com/remote-jobs/data/analyst-42","title":"Analyst",
         "company_name":"Example","publication_date":"2025-02-12T12:00:00",
         "candidate_required_location":"Worldwide","description":"<p>SQL &amp; BI</p><script>bad()</script>"}
        """;

    private class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2025, 2, 14, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private class Stub : HttpMessageHandler
    {
        public int Calls;
        public string Body = $$"""{"job-count":2,"jobs":[{{Row}},{{Row}}]}""";
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal("https://remotive.com/api/remote-jobs?limit=100", request.RequestUri!.AbsoluteUri);
            Calls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Body) });
        }
    }

    [Fact]
    public async Task ManualSearchPreservesAttributionAndRejectsUnsafePages()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            await using var app = Program.CreateApp([], dataDirectory: directory.FullName);
            await Program.MigrateAsync(app);
            await app.StartAsync();
            var factory = app.Services.GetRequiredService<IDbContextFactory<JobRadarDb>>();
            var stub = new Stub();
            var clock = new Clock();
            using var http = new HttpClient(stub);
            Task<string> Run() => new Remotive(http, factory, clock).Run(default);
            Assert.Equal("complete", await Run());
            clock.Now = clock.Now.AddHours(5);
            Assert.Equal("deferred", await Run());
            Assert.Equal(1, stub.Calls);
            clock.Now = clock.Now.AddHours(1);
            Assert.Equal("complete", await Run());
            stub.Body = stub.Body.Replace("remotive.com", "remotive.com.example.org");
            clock.Now = clock.Now.AddHours(6);
            Assert.Equal("invalid", await Run());
            Assert.Equal("deferred", await Run());
            Assert.Equal(3, stub.Calls);
            await using var db = await factory.CreateDbContextAsync();
            var job = await db.Jobs.SingleAsync();
            Assert.Equal("remote", job.WorkMode);
            Assert.Equal("Worldwide", job.Location);
            Assert.Equal("SQL & BI", job.Description);
            Assert.Equal(Link, job.ApplyUrl);
            using var local = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            using var response = await local.PostAsJsonAsync("/api/feed", new { track = "Revisar" });
            var feed = await response.Content.ReadFromJsonAsync<JsonElement>();
            var data = feed.GetProperty("items")[0].GetProperty("remotive");
            Assert.Equal(Link, data.GetProperty("originalUrl").GetString());
            Assert.Equal(clock.Now.AddHours(-6).UtcDateTime, data.GetProperty("lastSeenAt").GetDateTime());
            Assert.Equal(clock.Now.AddHours(-60).UtcDateTime, data.GetProperty("publishedAt").GetDateTime());
        }
        finally { directory.Delete(true); }
    }
}
