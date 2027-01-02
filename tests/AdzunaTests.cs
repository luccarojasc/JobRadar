using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobRadar.Api.Features.Adzuna;
using JobRadar.Api.Persistence;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public class AdzunaTests
{
    private const string Link = "https://www.adzuna.com.br/details/123";
    private static AdzunaOptions Options(string? id = "sample", string? query = "C# & BI") => new()
    {
        Enabled = true, PlanVerified = true, AppId = id, AppKey = "synthetic", Query = query,
        DailyBudget = 4, WeeklyBudget = 14, MonthlyBudget = 31
    };

    private class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UnixEpoch.AddDays(20000);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private class Stub : HttpMessageHandler
    {
        public int Calls;
        public HttpStatusCode Status = HttpStatusCode.OK;
        public string Body = """{"results":[]}""";
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            var uri = request.RequestUri!;
            Assert.Equal("https://api.adzuna.com/v1/api/jobs/br/search/1", uri.GetLeftPart(UriPartial.Path));
            Assert.Equal("C# & BI", QueryHelpers.ParseQuery(uri.Query)["what"].ToString());
            var response = new HttpResponseMessage(Status) { Content = new StringContent(Body) };
            if ((int)Status == 429) response.Headers.RetryAfter = new(TimeSpan.FromDays(2));
            return Task.FromResult(response);
        }
    }

    [Fact]
    public async Task IncompleteSettingsNeverSend()
    {
        var stub = new Stub();
        using var http = new HttpClient(stub);
        foreach (var options in new[] { new AdzunaOptions(), new() { Enabled = true }, Options(null), Options(query: "") })
            Assert.Equal(options.Status, (await new AdzunaClient(http, options, new Clock()).Search(default)).Code);
        Assert.Equal(0, stub.Calls);
    }

    [Theory]
    [InlineData("https://adzuna.com.example.org/a")]
    [InlineData("https://adzuna.com/a?app_key=test")]
    [InlineData("http://adzuna.com/a")]
    public async Task RejectsWholePageWithUnsafeLink(string link)
    {
        var stub = new Stub { Body = JsonSerializer.Serialize(new { results = new[] {
            new { id = "1", title = "A", redirect_url = Link }, new { id = "2", title = "B", redirect_url = link }
        } }) };
        using var http = new HttpClient(stub);
        var result = await new AdzunaClient(http, Options(), new Clock()).Search(default);
        Assert.Equal("invalid", result.Code);
        Assert.Empty(result.Jobs);
    }

    [Fact]
    public async Task SimulatedImportsPersistLimitsAndAttribution()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            await using var app = Program.CreateApp([], dataDirectory: directory.FullName);
            await Program.MigrateAsync(app);
            await app.StartAsync();
            Assert.Null(app.Services.GetService<AdzunaImport>());
            var factory = app.Services.GetRequiredService<IDbContextFactory<JobRadarDb>>();
            var clock = new Clock();
            var options = Options();
            var row = new { id = "123", title = "Analista", company = new { display_name = "Exemplo" }, redirect_url = Link };
            var stub = new Stub { Body = JsonSerializer.Serialize(new { results = new[] { row, row } }) };
            using var http = new HttpClient(stub);
            Task<string> Run() => new AdzunaImport(factory, new(http, options, clock), options, clock).Run(default);
            Assert.Equal("complete", await Run());
            clock.Now = clock.Now.AddHours(23);
            Assert.Equal("deferred", await Run());
            clock.Now = clock.Now.AddHours(1);
            Assert.Equal("complete", await Run());
            stub.Body = """{"results":[]}""";
            clock.Now = clock.Now.AddDays(1);
            Assert.Equal("complete", await Run());
            await using var db = await factory.CreateDbContextAsync();
            Assert.Single(await db.Jobs.ToListAsync());
            Assert.Null((await db.Listings.SingleAsync()).ClosedAt);
            using var local = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            using var response = await local.PostAsJsonAsync("/api/feed", new { track = "Revisar" });
            var feed = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(Link, feed.GetProperty("items")[0].GetProperty("adzuna").GetString());
            stub.Status = HttpStatusCode.TooManyRequests;
            clock.Now = clock.Now.AddDays(1);
            Assert.Equal("deferred", await Run());
            clock.Now = clock.Now.AddDays(1);
            Assert.Equal("deferred", await Run());
            stub.Status = HttpStatusCode.Forbidden;
            clock.Now = clock.Now.AddDays(1);
            Assert.Equal("denied", await Run());
            clock.Now = clock.Now.AddDays(1);
            Assert.Equal("disabled", await Run());
            Assert.Equal(5, stub.Calls);
        }
        finally { directory.Delete(true); }
    }
}
