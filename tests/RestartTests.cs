using System.Net.Http.Json;
using JobRadar.Api.Features.Appearance;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public class RestartTests
{
    [Fact]
    public async Task FreshHostRestoresSettingsAndSubmissionWithoutDuplicatingHistory()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var submitted = new DateTime(2025, 1, 2, 12, 0, 0, DateTimeKind.Utc);
            await using (var first = Program.CreateApp([], dataDirectory: directory.FullName))
            {
                await Program.MigrateAsync(first);
                await first.StartAsync();
                using var client = new HttpClient { BaseAddress = new Uri(first.Urls.Single()) };
                Assert.Equal("Light", (await client.GetFromJsonAsync<ThemeEndpoints.Selection>("/api/theme"))?.Theme);
                using var saved = await client.PutAsJsonAsync("/api/theme", new { theme = "Dark" });
                saved.EnsureSuccessStatusCode();

                await using var scope = first.Services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<JobRadarDb>();
                Assert.Empty(db.Jobs);
                db.Companies.Add(new Company { Id = 1, Name = "Example" });
                db.Jobs.Add(new Job { Id = 1, CompanyId = 1, Title = "Example", FirstSeenAt = submitted });
                await db.SaveChangesAsync();
                var store = scope.ServiceProvider.GetRequiredService<JobStore>();
                await store.TrackAsync(1, submitted);
                await store.ConfirmAsync(1, submitted);
                await first.StopAsync();
            }

            Assert.True(File.Exists(Path.Combine(directory.FullName, "JobRadar.db")));
            await using var second = Program.CreateApp([], dataDirectory: directory.FullName);
            await Program.MigrateAsync(second);
            await second.StartAsync();
            using var restarted = new HttpClient { BaseAddress = new Uri(second.Urls.Single()) };
            Assert.Equal("Dark", (await restarted.GetFromJsonAsync<ThemeEndpoints.Selection>("/api/theme"))?.Theme);
            await using var reopened = second.Services.CreateAsyncScope();
            var restored = reopened.ServiceProvider.GetRequiredService<JobRadarDb>();
            Assert.Empty(await restored.Database.GetPendingMigrationsAsync());
            Assert.Single(restored.Preferences);
            var tracking = reopened.ServiceProvider.GetRequiredService<JobStore>();
            Assert.Equal(submitted, await tracking.ConfirmAsync(1, submitted.AddDays(1)));
            Assert.Equal(new[] { Stage.Saved, Stage.Submitted },
                await restored.StageChanges.OrderBy(e => e.Id).Select(e => e.Stage).ToArrayAsync());
            await second.StopAsync();
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
