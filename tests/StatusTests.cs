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
}
