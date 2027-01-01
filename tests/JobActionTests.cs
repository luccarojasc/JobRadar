using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public class JobActionTests
{
    [Fact]
    public async Task SaveDiscardUndoAndRestartKeepOneHistory()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            await using (var app = Program.CreateApp([], dataDirectory: directory.FullName))
            {
                await Program.MigrateAsync(app);
                await app.StartAsync();
                using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
                await using var scope = app.Services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<JobRadarDb>();
                db.Companies.Add(new Company { Id = 1, Name = "Example" });
                db.Jobs.Add(new Job { Id = 1, CompanyId = 1, Title = "Job", Description = "Details",
                    FirstSeenAt = DateTime.UtcNow, Note = "Keep" });
                await db.SaveChangesAsync();
                db.ChangeTracker.Clear();
                async Task<int> Saved()
                {
                    using var response = await client.PostAsJsonAsync("/api/feed", new { track = "Salvas" });
                    response.EnsureSuccessStatusCode();
                    return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("total").GetInt32();
                }
                const string path = "/api/jobs/1/";
                (await client.PutAsync(path + "save", null)).EnsureSuccessStatusCode();
                (await client.PutAsync(path + "save", null)).EnsureSuccessStatusCode();
                Assert.Equal(1, await Saved());
                Assert.Single(db.StageChanges);
                Assert.Null(db.Applications.AsNoTracking().Single().SubmittedAt);
                Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(path + "discard",
                    new { reason = "invalid" })).StatusCode);
                using var hidden = await client.PostAsJsonAsync(path + "discard", new { reason = "Localização" });
                hidden.EnsureSuccessStatusCode();
                var receipt = await hidden.Content.ReadFromJsonAsync<JsonElement>();
                Assert.Equal(0, await Saved());
                Assert.Single((await client.GetFromJsonAsync<JsonElement[]>("/api/discards/pending"))!);
                Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsync(path + "save", null)).StatusCode);
                (await client.PostAsJsonAsync(path + "undo", receipt)).EnsureSuccessStatusCode();
                Assert.Equal(1, await Saved());
                Assert.Null(db.Jobs.AsNoTracking().Single().DiscardReason);
                await scope.ServiceProvider.GetRequiredService<JobStore>().ConfirmAsync(1, DateTime.UtcNow);
                Assert.Equal(0, await Saved());
                Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsync(path + "save", null)).StatusCode);
                (await client.PostAsJsonAsync(path + "discard", new { })).EnsureSuccessStatusCode();
                Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(path + "undo", receipt)).StatusCode);
                var expired = DateTime.UtcNow.AddMinutes(-1);
                await db.Jobs.ExecuteUpdateAsync(set => set.SetProperty(j => j.DiscardedAt, expired));
                Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(path + "undo",
                    new { discardedAt = expired })).StatusCode);
                await app.StopAsync();
            }
            await using var restored = Program.CreateApp([], dataDirectory: directory.FullName);
            await Program.MigrateAsync(restored);
            await using var restoredScope = restored.Services.CreateAsyncScope();
            var store = restoredScope.ServiceProvider.GetRequiredService<JobRadarDb>();
            var job = store.Jobs.Single();
            Assert.Null(job.Description);
            Assert.Null(job.DiscardReason);
            Assert.Equal("Keep", job.Note);
            Assert.NotNull(store.Applications.Single().SubmittedAt);
            Assert.Equal(2, store.StageChanges.Count());
        }
        finally { directory.Delete(true); }
    }
}
