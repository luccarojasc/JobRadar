using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Xunit;

public class LocalDataTests
{
    [Fact]
    public async Task RoundTripsRecordsAndRejectsOccupiedOrInvalidRestore()
    {
        var source = Directory.CreateTempSubdirectory();
        var destination = Directory.CreateTempSubdirectory();
        try
        {
            await using var original = Program.CreateApp([], dataDirectory: source.FullName);
            await using var restored = Program.CreateApp([], dataDirectory: destination.FullName);
            await Program.MigrateAsync(original);
            await Program.MigrateAsync(restored);
            await original.StartAsync();
            await restored.StartAsync();
            using var first = new HttpClient { BaseAddress = new Uri(original.Urls.Single()) };
            using var second = new HttpClient { BaseAddress = new Uri(restored.Urls.Single()) };
            (await first.PostAsJsonAsync("/api/manual", new { title = "Analista", company = "Exemplo", description = "SQL" }))
                .EnsureSuccessStatusCode();
            (await first.PutAsync("/api/jobs/1/submission", null)).EnsureSuccessStatusCode();
            (await first.PutAsJsonAsync("/api/jobs/1/notes/application", new { text = "Nota fictícia", expectedText = "" }))
                .EnsureSuccessStatusCode();
            (await first.PostAsJsonAsync("/api/answers", new { prompt = "SQL?", language = "pt", text = "Exemplo" }))
                .EnsureSuccessStatusCode();
            var copy = (await first.GetFromJsonAsync<JsonObject>("/api/local-data/export"))!;
            var corrupt = copy.DeepClone();
            corrupt["applications"]![0]!["jobId"] = 999;
            Assert.Equal(HttpStatusCode.BadRequest, (await second.PostAsJsonAsync("/api/local-data/import", corrupt)).StatusCode);
            Assert.Equal("[]", await second.GetStringAsync("/api/applications"));
            (await second.PostAsJsonAsync("/api/local-data/import", copy)).EnsureSuccessStatusCode();
            var result = (await second.GetFromJsonAsync<JsonObject>("/api/local-data/export"))!;
            Assert.True(JsonNode.DeepEquals(copy, result));
            Assert.Equal(HttpStatusCode.Conflict, (await second.PostAsJsonAsync("/api/local-data/import", copy)).StatusCode);
        }
        finally
        {
            source.Delete(true);
            destination.Delete(true);
        }
    }
}
