using System.Net;
using System.Net.Http.Json;
using Xunit;
using Draft = JobRadar.Api.Features.Resumes.ResumeEndpoints.Draft;

public class ResumeTests
{
    private const string Path = "/api/resumes";

    [Fact]
    public async Task ResolvesExactPairAcrossRestartsAndRejectsStaleChanges()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            const string original = "  \\documentclass{article}\r\n% Exemplo\r\n\\begin{document}A & B\\end{document}\r\n";
            await using (var app = Program.CreateApp([], dataDirectory: root.FullName))
            {
                await Program.MigrateAsync(app);
                await app.StartAsync();
                using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
                foreach (var entry in new[] { new Draft("Área", "pt-BR", original, null),
                    new Draft("Área", "en", "Example", null), new Draft("Outra", "pt", "Outra base", null) })
                    (await client.PutAsJsonAsync(Path, entry)).EnsureSuccessStatusCode();
                var duplicate = await client.PutAsJsonAsync(Path, new Draft(" A\u0301REA ", "pt", "Duplicate", null));
                Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
                await app.StopAsync();
            }
            await using var restarted = Program.CreateApp([], dataDirectory: root.FullName);
            await Program.MigrateAsync(restarted);
            await restarted.StartAsync();
            using var http = new HttpClient { BaseAddress = new Uri(restarted.Urls.Single()) };
            var metadata = await http.GetStringAsync(Path);
            Assert.DoesNotContain("documentclass", metadata);
            Assert.DoesNotContain("latex", metadata);
            Task<HttpResponseMessage> Select(string area, string language) =>
                http.PostAsJsonAsync(Path + "/select", new { area, language });
            async Task<Draft> Read(string area, string language) =>
                (await (await Select(area, language)).Content.ReadFromJsonAsync<Draft>())!;
            var pt = await Read("área", "Português");
            Assert.Equal(original, pt.Latex);
            Assert.Equal("Example", (await Read("Área", "en-US")).Latex);
            Assert.Equal(HttpStatusCode.NotFound, (await Select("Outra", "en")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await Select("Área", "pt/en")).StatusCode);
            (await http.PutAsJsonAsync(Path, pt with { Latex = "Versão nova" })).EnsureSuccessStatusCode();
            Assert.Equal(HttpStatusCode.Conflict, (await http.PutAsJsonAsync(Path, pt)).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await http.DeleteAsync(Path + "/" + pt.Revision)).StatusCode);
            var current = await Read("Área", "pt");
            Assert.Equal("Versão nova", current.Latex);
            (await http.DeleteAsync(Path + "/" + current.Revision)).EnsureSuccessStatusCode();
            Assert.Equal(HttpStatusCode.NotFound, (await Select("Área", "pt")).StatusCode);
            Assert.Equal("Example", (await Read("Área", "en")).Latex);
            Assert.Equal("Outra base", (await Read("Outra", "pt")).Latex);
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public async Task InvalidInputsLeaveCatalogEmpty()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            await using var app = Program.CreateApp([], dataDirectory: root.FullName);
            await Program.MigrateAsync(app);
            await app.StartAsync();
            using var http = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            foreach (var input in new[] {
                new Draft("", "pt", "Example", null), new Draft("Area", "es", "Example", null),
                new Draft("Area", "en", " ", null), new Draft("Area", "en", "A\0B", null),
                new Draft("Area", "pt", new string('x', 250001), null) })
                Assert.Equal(HttpStatusCode.BadRequest, (await http.PutAsJsonAsync(Path, input)).StatusCode);
            Assert.Equal("[]", await http.GetStringAsync(Path));
        }
        finally { root.Delete(true); }
    }
}
