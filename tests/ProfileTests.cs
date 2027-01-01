using System.Net;
using System.Net.Http.Json;
using JobRadar.Api.Features.Profiles;
using Xunit;

public class ProfileTests
{
    private static readonly Editor Sample = new(new("Example"), new(), ["Role"], ["Lab"], [], [], [],
        [new("Example", "Tools", 3)], new() { ["Area"] = 100 }, new(Floor: 10), new(Remote: true));

    [Fact]
    public void RejectsInvalidRules()
    {
        Assert.Null(ProfileEndpoints.Validate(Sample));
        Assert.NotNull(ProfileEndpoints.Validate(Sample with { Salary = new(Minimum: 20, Target: 10) }));
        Assert.NotNull(ProfileEndpoints.Validate(Sample with { Weights = new() { ["Area"] = 99 } }));
        Assert.NotNull(ProfileEndpoints.Validate(Sample with { Skills = [new("X", "Y", 6)] }));
        Assert.NotNull(ProfileEndpoints.Validate(Sample with { Skills = [Sample.Skills[0], new(" example ", "Y", 0)] }));
        Assert.NotNull(ProfileEndpoints.Validate(Sample with { Experience = [null!] }));
    }

    [Fact]
    public async Task ProfileSurvivesRestartAndRejectedUpdate()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            foreach (var first in new[] { true, false })
            {
                await using var app = Program.CreateApp([], dataDirectory: directory.FullName);
                await Program.MigrateAsync(app);
                await app.StartAsync();
                using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
                if (first)
                {
                    Assert.Empty((await client.GetFromJsonAsync<Editor>("/api/profile"))!.Skills);
                    (await client.PutAsJsonAsync("/api/theme", new { theme = "Dark" })).EnsureSuccessStatusCode();
                    (await client.PutAsJsonAsync("/api/profile", Sample)).EnsureSuccessStatusCode();
                    var invalid = await client.PutAsJsonAsync("/api/profile", Sample with { Skills = [], Languages = [""] });
                    Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
                }
                var saved = await client.GetFromJsonAsync<Editor>("/api/profile");
                Assert.Equal(Sample.Skills, saved!.Skills);
                Assert.Equal(Sample.Salary, saved.Salary);
                Assert.Equal(Sample.Weights, saved.Weights);
                Assert.Equal(Sample.Contact, saved.Contact);
                Assert.Contains("Dark", await client.GetStringAsync("/api/theme"));
                if (!first)
                {
                    (await client.PutAsJsonAsync("/api/profile", Sample with { Skills = [] })).EnsureSuccessStatusCode();
                    Assert.Empty((await client.GetFromJsonAsync<Editor>("/api/profile"))!.Skills);
                }
                await app.StopAsync();
            }
        }
        finally { directory.Delete(true); }
    }
}
