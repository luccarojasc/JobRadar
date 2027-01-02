using System.Net.Http.Json;
using System.Text.Json;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public class SubmissionTests
{
    [Fact]
    public async Task RepeatedConfirmationPreservesDateAndSingleHistoryEntry()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            await using var app = Program.CreateApp([], dataDirectory: root.FullName);
            await Program.MigrateAsync(app);
            await app.StartAsync();
            using var http = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            async Task<int> Import(string title)
            {
                using var response = await http.PostAsJsonAsync("/api/manual", new { title, company = "Fictícia", description = title });
                response.EnsureSuccessStatusCode();
                return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
            }
            var first = await Import("Analista");
            var second = await Import("Engenheiro");
            (await http.PutAsync($"/api/jobs/{first}/save", null)).EnsureSuccessStatusCode();
            var receipts = await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
            {
                using var response = await http.PutAsync($"/api/jobs/{first}/submission", null);
                response.EnsureSuccessStatusCode();
                return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("submittedAt").GetDateTime();
            }));
            Assert.Equal(receipts[0], receipts[1]);
            using var opened = await http.PostAsync($"/api/jobs/{second}/open", null);
            var prior = (await opened.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("previous");
            Assert.Equal("Analista", prior.GetProperty("title").GetString());
            Assert.Equal(receipts[0], prior.GetProperty("submittedAt").GetDateTime());

            await using var db = await app.Services.GetRequiredService<IDbContextFactory<JobRadarDb>>().CreateDbContextAsync();
            Assert.Equal(first, (await db.Applications.SingleAsync()).JobId);
            Assert.Equal(receipts[0], (await db.StageChanges.SingleAsync(s => s.Stage == Stage.Submitted)).AtUtc);
        }
        finally { root.Delete(true); }
    }
}
