using System.Net;
using System.Net.Http.Json;
using JobRadar.Api.Features.Appearance;
using JobRadar.Api.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public class ThemeTests
{
    [Fact]
    public async Task ThemeSurvivesRequestsAndRejectsUnknownValues()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var builder = WebApplication.CreateBuilder();
            builder.Services.AddDbContext<JobRadarDb>(options =>
                JobRadarDb.Configure(options, Path.Combine(root.FullName, "test.db")));
            await using var app = builder.Build();
            app.MapTheme();
            await Program.MigrateAsync(app);
            app.Urls.Add("http://127.0.0.1:0");
            await app.StartAsync();
            using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            const string path = "/api/theme";
            Assert.Equal("Light", (await client.GetFromJsonAsync<ThemeEndpoints.Selection>(path))?.Theme);
            using var saved = await client.PutAsJsonAsync(path, new { theme = "Dark" });
            Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);
            using var invalid = await client.PutAsJsonAsync(path, new { theme = "Other" });
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            Assert.Equal("Dark", (await client.GetFromJsonAsync<ThemeEndpoints.Selection>(path))?.Theme);
        }
        finally
        {
            root.Delete(true);
        }
    }
}
