using System.Net.Http.Json;
using Xunit;

public class CsvExportTests
{
    [Fact]
    public async Task ExportsFilteredFeedAndBoardWithEscapedCells()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            await using var app = Program.CreateApp([], dataDirectory: root.FullName);
            await Program.MigrateAsync(app);
            await app.StartAsync();
            using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            for (var i = 0; i < 22; i++)
            {
                var title = i == 0 ? "=Teste; \"ação\"" : "Analista " + i;
                var company = i == 21 ? "Outra" : "Exemplo";
                using var imported = await client.PostAsJsonAsync("/api/manual", new { title, company, description = "SQL" });
                imported.EnsureSuccessStatusCode();
            }
            using var feed = await client.PostAsJsonAsync("/api/feed/csv",
                new { track = "Revisar", company = "EXEMPLO", page = 2 });
            feed.EnsureSuccessStatusCode();
            Assert.Equal("text/csv", feed.Content.Headers.ContentType!.MediaType);
            var bytes = await feed.Content.ReadAsByteArrayAsync();
            Assert.True(bytes.AsSpan().StartsWith(new byte[] { 0xef, 0xbb, 0xbf }));
            var body = System.Text.Encoding.UTF8.GetString(bytes);
            Assert.Equal(22, body.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
            Assert.Contains("\"'=Teste; \"\"ação\"\"\"", body);
            Assert.DoesNotContain("Outra", body);

            (await client.PutAsync("/api/jobs/1/submission", null)).EnsureSuccessStatusCode();
            var board = await client.GetStringAsync("/api/applications/csv");
            Assert.Contains("\"Submitted\"", board);
            Assert.Contains("ação", board);
            Assert.DoesNotContain("Analista 1", board);
        }
        finally { root.Delete(true); }
    }
}
