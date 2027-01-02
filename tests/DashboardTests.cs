using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public class DashboardTests
{
    [Fact]
    public async Task ResponseCohortUsesSubmissionDateAndCountsEachApplicationOnce()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            await using var app = Program.CreateApp([], dataDirectory: root.FullName);
            await Program.MigrateAsync(app);
            await app.StartAsync();
            using var http = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            var factory = app.Services.GetRequiredService<IDbContextFactory<JobRadarDb>>();
            await using var db = await factory.CreateDbContextAsync();
            var company = new Company { Name = "Example" };
            db.Companies.Add(company);
            await db.SaveChangesAsync();
            var now = DateTime.UtcNow;
            async Task Track(string title, Stage stage, DateTime? submitted = null, DateTime? reply = null)
            {
                var job = new Job { CompanyId = company.Id, Title = title, OverallScore = 85,
                    FirstSeenAt = now.AddDays(-1) };
                db.Jobs.Add(job);
                await db.SaveChangesAsync();
                db.Applications.Add(new Application { JobId = job.Id, SubmittedAt = submitted, FirstReplyAt = reply });
                db.StageChanges.Add(new StageChange { JobId = job.Id, Stage = stage, AtUtc = now });
                await db.SaveChangesAsync();
            }
            async Task<JsonElement> Read(int days) => await http.GetFromJsonAsync<JsonElement>("/api/dashboard?days=" + days);

            Assert.Equal(JsonValueKind.Null, (await Read(7)).GetProperty("response").GetProperty("percent").ValueKind);
            Assert.Equal(HttpStatusCode.BadRequest, (await http.GetAsync("/api/dashboard?days=8")).StatusCode);
            await Track("Prepared", Stage.Ready);
            await Track("Older application, recent reply", Stage.Rejected, now.AddDays(-10), now.AddDays(-1));
            await Track("Recent application", Stage.Submitted, now.AddDays(-2));
            var shortPeriod = await Read(7);
            Assert.Equal(3, shortPeriod.GetProperty("priority").GetInt32());
            Assert.Equal(3, shortPeriod.GetProperty("unread").GetInt32());
            Assert.Equal(1, shortPeriod.GetProperty("ready").GetInt32());
            Assert.Equal(1, shortPeriod.GetProperty("active").GetInt32());
            Assert.Equal(0m, shortPeriod.GetProperty("response").GetProperty("percent").GetDecimal());
            var longPeriod = (await Read(30)).GetProperty("response");
            Assert.Equal(2, longPeriod.GetProperty("submitted").GetInt32());
            Assert.Equal(1, longPeriod.GetProperty("replied").GetInt32());
            Assert.Equal(50m, longPeriod.GetProperty("percent").GetDecimal());
        }
        finally { root.Delete(true); }
    }
}
