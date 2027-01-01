using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobRadar.Api.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public class FeedTests
{
    [Fact]
    public async Task FiltersBeforePagingAndRecordsOnlyFirstOpen()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            await using var app = Program.CreateApp([], dataDirectory: directory.FullName);
            await Program.MigrateAsync(app);
            await app.StartAsync();
            using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            await using var scope = app.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<JobRadarDb>();
            db.Companies.Add(new Company { Id = 1, Name = "Fábrica" });
            for (int i = 1; i <= 16; i++)
            {
                db.Jobs.Add(new Job
                {
                    Id = i, CompanyId = 1, Title = "Analista", Description = "Automação",
                    WorkMode = "hybrid", Location = "Goiânia", FirstSeenAt = DateTime.UnixEpoch,
                    OverallScore = i == 1 ? 100 : 90,
                    ClosedAt = i == 12 ? DateTime.UtcNow : null, DiscardedAt = i == 13 ? DateTime.UtcNow : null,
                    BreakdownJson = i switch
                    {
                        14 => """{"eligible":false,"track":"Fora do alvo"}""",
                        15 => """{"eligible":true,"track":"Pleno"}""",
                        16 => null,
                        _ => """{"eligible":true,"track":"Principal","matchedArea":"Dados"}"""
                    }
                });
            }
            db.Applications.Add(new Application { JobId = 12, SubmittedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
            async Task<JsonElement> List(object input)
            {
                using var response = await client.PostAsJsonAsync("/api/feed", input);
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadFromJsonAsync<JsonElement>();
            }
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/feed/size", new { pageSize = 11 })).StatusCode);
            (await client.PutAsJsonAsync("/api/feed/size", new { pageSize = 10 })).EnsureSuccessStatusCode();
            var result = await List(new { keyword = "automacao", company = "fabrica", area = "dados", location = "goiania", mode = "Híbrido" });
            Assert.Equal(11, result.GetProperty("total").GetInt32());
            var items = result.GetProperty("items");
            Assert.Equal(10, items.GetArrayLength());
            Assert.Equal(1, items[0].GetProperty("id").GetInt32());
            Assert.False(items[0].GetProperty("viewed").GetBoolean());
            Assert.Equal("Analista", items[0].GetProperty("previous").GetProperty("title").GetString());
            var last = await List(new { page = 99 });
            Assert.Equal(2, last.GetProperty("page").GetInt32());
            Assert.Equal(2, last.GetProperty("items")[0].GetProperty("id").GetInt32());
            Assert.Equal(1, last.GetProperty("counts").GetProperty("Pleno").GetInt32());
            Assert.Equal(1, last.GetProperty("counts").GetProperty("Revisar").GetInt32());
            Assert.Equal(0, (await List(new { keyword = "%" })).GetProperty("total").GetInt32());
            async Task<DateTime> Open()
            {
                using var response = await client.PostAsync("/api/jobs/1/open", null);
                response.EnsureSuccessStatusCode();
                return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("viewedAt").GetDateTime();
            }
            Assert.Equal(await Open(), await Open());
            Assert.Equal(10, (await List(new { unread = true })).GetProperty("total").GetInt32());
            foreach (var id in new[] { 12, 13, 14, 100 })
                Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/jobs/{id}/open", null)).StatusCode);
            await app.StopAsync();
        }
        finally { directory.Delete(true); }
    }
}
