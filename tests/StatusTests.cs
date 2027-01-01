using System.Net;
using System.Text.Json;
using Xunit;

public class StatusTests
{
    [Fact]
    public async Task HealthIsServedOnLoopbackOnly()
    {
        await using var app = Program.CreateApp([]);
        await app.StartAsync();

        var address = new Uri(Assert.Single(app.Urls));
        Assert.True(IPAddress.IsLoopback(IPAddress.Parse(address.Host)));

        using var client = new HttpClient { BaseAddress = address };
        using var response = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("ok", body.RootElement.GetProperty("status").GetString());
    }

    [Fact]
    public async Task ServesOnlyTheUiDirectoryAndRejectsForeignHostsAndOrigins()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var ui = root.CreateSubdirectory("ui");
            File.WriteAllText(Path.Combine(ui.FullName, "index.html"), "<main>JobRadar</main>");
            File.WriteAllText(Path.Combine(root.FullName, "private.txt"), "outside");
            await using var app = Program.CreateApp([], ui.FullName);
            await app.StartAsync();
            var address = new Uri(Assert.Single(app.Urls));
            using var client = new HttpClient { BaseAddress = address };
            Assert.Equal("<main>JobRadar</main>", await client.GetStringAsync("/"));
            using var missing = await client.GetAsync("/private.txt");
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
            client.DefaultRequestHeaders.Add("Origin", "https://example.org");
            using var foreign = await client.GetAsync("/health");
            Assert.Equal(HttpStatusCode.Forbidden, foreign.StatusCode);
            client.DefaultRequestHeaders.Remove("Origin");
            client.DefaultRequestHeaders.Host = "example.org";
            using var rebound = await client.GetAsync("/");
            Assert.Equal(HttpStatusCode.Forbidden, rebound.StatusCode);
        }
        finally
        {
            root.Delete(true);
        }
    }
}
