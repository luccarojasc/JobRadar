using System.Net.Http.Json;
using JobRadar.Api.Features.Profiles;
using JobRadar.Api.Features.Scoring;
using JobRadar.Api.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public class RankingTests
{
    private static readonly Editor Sample = new(new(), new(), ["2 anos"], ["10 anos"], [], [], [],
        [new("Alpha", "Tools", 5), new("Azure", "Tools", 4)], new() { ["Design"] = 60, ["Research"] = 40 },
        new(30, 10, 20, 40, 50, "Research"), new("Híbrido", "BA", "Capital", "Interior", null, true, true));

    private static Job Opening() => new()
    {
        FirstSeenAt = DateTime.UtcNow,
        Title = "Design Junior", Location = "Capital, BA", WorkMode = "hybrid", BrazilEligible = true,
        Currency = "BRL", GrossMonthlyBrlMinCents = 5000,
        RequirementsJson = """{"required":["Alpha"],"preferred":["Alpha"],"transferable":["Alpha"],"years":2}"""
    };

    [Theory]
    [InlineData(85, "Prioritária")]
    [InlineData(84.999, "Recomendada")]
    [InlineData(75, "Recomendada")]
    [InlineData(65, "Considerar")]
    [InlineData(50, "Baixa prioridade")]
    [InlineData(49.999, "Pouco compatível")]
    public void BandBeforeRounding(double score, string band) => Assert.Equal(band, Ranking.Band((decimal)score));

    [Theory]
    [InlineData(5000, 15)]
    [InlineData(4000, 13)]
    [InlineData(3000, 11)]
    [InlineData(2000, 8)]
    [InlineData(1999, 4)]
    [InlineData(1000, 4)]
    [InlineData(999, null)]
    public void PayTiersUseCents(int amount, int? points)
    {
        var job = Opening();
        job.GrossMonthlyBrlMinCents = amount;
        job.Area = "Research";
        var result = Ranking.Evaluate(job, Sample);
        Assert.Equal(points, result.Pay);
        Assert.Equal(points.HasValue, result.Eligible);
    }

    [Theory]
    [InlineData("Director of Engineering", "Fora do alvo")]
    [InlineData("Diretora de Operações", "Fora do alvo")]
    [InlineData("Design Júnior de Active Directory", "Principal")]
    [InlineData("Analista de Diretoria", "Revisar")]
    [InlineData("Analista Júnior", "Revisar")]
    [InlineData("Design Júnior", "Principal")]
    public void LeadershipUsesCompleteWords(string title, string track)
    {
        var job = Opening();
        job.Title = title;
        Assert.Equal(track, Ranking.Evaluate(job, Sample).Track);
    }

    [Theory]
    [InlineData("London", "onsite", false)]
    [InlineData("Londres", "Híbrido", false)]
    [InlineData("London", "remote", true)]
    [InlineData("London / Brasil", "hybrid", true)]
    [InlineData("Example, MG", "hybrid", false)]
    [InlineData("Example, MG / Brasil", "hybrid", true)]
    [InlineData("Unknown", "onsite", true)]
    public void OfficeRestrictionsRespectModeAndAmbiguity(string location, string mode, bool eligible)
    {
        var job = Opening();
        job.BrazilEligible = null;
        job.Location = location;
        job.WorkMode = mode;
        Assert.Equal(eligible, Ranking.Evaluate(job, Sample).Eligible);
    }

    [Fact]
    public void FullScoreAndUnknownPay()
    {
        var job = Opening();
        Assert.Equal(100m, Ranking.Evaluate(job, Sample).Overall);
        job.Currency = "USD";
        var result = Ranking.Evaluate(job, Sample);
        Assert.Equal(85, result.Available);
        Assert.Equal(100m, result.Overall);
        Assert.Null(result.Pay);
        job.Currency = null;
        job.GrossMonthlyBrlMinCents = null;
        job.RequirementsJson = """{"required":["Alpha"],"years":4}""";
        job.WorkMode = "onsite";
        result = Ranking.Evaluate(job, Sample);
        Assert.Equal(68m, result.Earned);
        Assert.Equal(80m, result.Overall);
        Assert.Equal(10m, result.Experience);
    }

    [Fact]
    public void OverlapAndCrossingAreExplained()
    {
        var job = Opening();
        job.Area = "Research / Design";
        job.GrossMonthlyBrlMinCents = 900;
        job.GrossMonthlyBrlMaxCents = 5000;
        var result = Ranking.Evaluate(job, Sample);
        Assert.True(result.Eligible);
        Assert.Equal(25, result.Area);
        Assert.Null(result.Pay);
        Assert.Contains(result.Reasons, x => x.Contains("cruza"));
    }

    [Fact]
    public void DistinguishesFormalAndPreferredCredentialsAndRelatedSkills()
    {
        var job = Opening();
        job.RequirementsJson = """{"required":["AWS"],"preferredCertificates":["Example"]}""";
        var result = Ranking.Evaluate(job, Sample);
        Assert.True(result.Eligible);
        Assert.Equal(8m, result.Skills.Required);
        Assert.Equal(0m, result.Skills.Preferred);
        Assert.Equal(32m, result.Technical);
        job.RequirementsJson = """{"mandatoryCertificates":["Example"]}""";
        Assert.False(Ranking.Evaluate(job, Sample).Eligible);
        Assert.True(Ranking.Evaluate(job, Sample with { Certifications = ["Example"] }).Eligible);
    }

    [Fact]
    public void ProjectPracticeDoesNotBecomeEmployment()
    {
        var job = Opening();
        job.WorkLanguage = "Português ou inglês";
        job.RequirementsJson = """{"required":["Example"],"years":3}""";
        var result = Ranking.Evaluate(job, Sample with { Experience = [], Projects = ["Implementei Example por 3 anos"] });
        Assert.True(result.Eligible);
        Assert.Equal(4m, result.Skills.Required);
        Assert.Equal(5m, result.Experience);
    }

    [Fact]
    public void ExclusionsAndMidLevelTrack()
    {
        var job = Opening();
        job.Title = "Design Pleno";
        Assert.Equal("Pleno", Ranking.Evaluate(job, Sample).Track);
        job.Title = "Design Sênior";
        job.Location = "Another, MG";
        job.BrazilEligible = false;
        job.GrossMonthlyBrlMinCents = 1500;
        var result = Ranking.Evaluate(job, Sample);
        Assert.Equal(4, result.Exclusions.Count);
        Assert.Null(result.Overall);
    }

    [Fact]
    public async Task SavingProfileRecalculatesOnlyActiveJobs()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            await using var app = Program.CreateApp([], dataDirectory: directory.FullName);
            await Program.MigrateAsync(app);
            await app.StartAsync();
            using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            await using var scope = app.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<JobRadarDb>();
            db.Companies.Add(new Company { Id = 1, Name = "Example" });
            for (var id = 1; id <= 3; id++)
            {
                var job = Opening();
                job.CompanyId = 1;
                job.Id = id;
                job.FirstSeenAt = DateTime.UtcNow;
                if (id == 2) job.ClosedAt = DateTime.UtcNow;
                if (id == 3) job.DiscardedAt = DateTime.UtcNow;
                db.Jobs.Add(job);
            }
            await db.SaveChangesAsync();
            (await client.PutAsJsonAsync("/api/profile", Sample)).EnsureSuccessStatusCode();
            Assert.Contains("\"overall\":100", await client.GetStringAsync("/api/jobs/1/score"));
            (await client.PutAsJsonAsync("/api/profile", Sample with { Skills = [] })).EnsureSuccessStatusCode();
            Assert.Contains("\"overall\":70", await client.GetStringAsync("/api/jobs/1/score"));
            db.ChangeTracker.Clear();
            Assert.All(db.Jobs.Where(j => j.Id > 1), j => Assert.Null(j.ScoredAt));
            await app.StopAsync();
        }
        finally { directory.Delete(true); }
    }
}
