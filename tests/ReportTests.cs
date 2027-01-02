using System.Net;
using System.Text.Json;
using JobRadar.Api.Features.Outlook;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public class ReportTests
{
    private static readonly DateTimeOffset Now = new(2025, 1, 6, 10, 59, 0, TimeSpan.Zero);

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Graph : HttpMessageHandler
    {
        public int Calls;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://graph.microsoft.com/v1.0/me/sendMail", request.RequestUri!.AbsoluteUri);
            using var payload = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var message = payload.RootElement.GetProperty("message");
            var recipient = Assert.Single(message.GetProperty("toRecipients").EnumerateArray());
            Assert.Equal("owner@example.invalid", recipient.GetProperty("emailAddress").GetProperty("address").GetString());
            Assert.StartsWith("[JobRadar]", message.GetProperty("subject").GetString());
            Assert.Equal("x-jobradar-report",
                Assert.Single(message.GetProperty("internetMessageHeaders").EnumerateArray()).GetProperty("name").GetString());
            return new HttpResponseMessage(HttpStatusCode.Accepted);
        }
    }

    [Fact]
    public void ResolvesLatestDuePeriodAcrossLocalClockBoundaries()
    {
        Assert.Equal(new DateTimeOffset(2025, 1, 5, 11, 0, 0, TimeSpan.Zero), ReportDelivery.Latest(Now, false).Through);
        Assert.Equal(new DateTimeOffset(2025, 1, 6, 11, 0, 0, TimeSpan.Zero), ReportDelivery.Latest(Now.AddMinutes(1), false).Through);
        Assert.Equal(new DateTimeOffset(2025, 1, 5, 21, 0, 0, TimeSpan.Zero), ReportDelivery.Latest(Now, true).Through);
    }

    [Fact]
    public async Task CatchesUpOnePeriodPerCadenceAndSuppressesClaimedItems()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            await using var app = Program.CreateApp(["--Outlook:Reports=true", "--Outlook:ImportantAlerts=true"], dataDirectory: root.FullName);
            await Program.MigrateAsync(app);
            var factory = app.Services.GetRequiredService<IDbContextFactory<JobRadarDb>>();
            await using var db = await factory.CreateDbContextAsync();
            var company = new Company { Name = "Example" };
            db.Companies.Add(company);
            await db.SaveChangesAsync();
            var job = new Job { CompanyId = company.Id, Title = "Fictional analyst", FirstSeenAt = Now.UtcDateTime.AddHours(-3) };
            db.Jobs.Add(job);
            await db.SaveChangesAsync();
            db.Applications.Add(new Application { JobId = job.Id, SubmittedAt = Now.UtcDateTime.AddHours(-2) });
            db.StageChanges.Add(new StageChange { JobId = job.Id, Stage = Stage.TechnicalTest, AtUtc = Now.UtcDateTime.AddHours(-1) });
            await db.SaveChangesAsync();
            var graph = new Graph();
            using var http = new HttpClient(graph);
            var service = new ReportDelivery(http, factory, new Clock(), app.Configuration);
            var past = Now.AddDays(-30).ToString("O");
            var pending = await service.Pending(new Dictionary<string, string>
                { ["report:daily"] = past, ["report:weekly"] = past }, default);
            Assert.Equal(3, pending.Count);
            Assert.Contains("Fictional analyst", pending.Single(p => p.Key == "report:important").Body);
            foreach (var report in pending)
                Assert.Equal(HttpStatusCode.Accepted, (await service.Send("synthetic", "owner@example.invalid", report, default)).Status);
            Assert.Equal(3, graph.Calls);
            Assert.Empty(await service.Pending(pending.ToDictionary(p => p.Key, p => p.Marker), default));
        }
        finally { root.Delete(true); }
    }
}
