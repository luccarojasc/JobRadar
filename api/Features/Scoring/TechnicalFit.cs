using System.Text.Json;
using JobRadar.Api.Features.Profiles;
using JobRadar.Api.Persistence;

namespace JobRadar.Api.Features.Scoring;

public record Requirements(string[]? Required = null, string[]? Preferred = null,
    string[]? Transferable = null, string[]? MandatoryCertificates = null,
    string[]? PreferredCertificates = null, int? Years = null);
public record Fit(decimal? Required, decimal? Preferred, decimal? Transferable, int? Years)
{
    public decimal? Percent
    {
        get
        {
            var available = (Required.HasValue ? 20 : 0) + (Preferred.HasValue ? 5 : 0) +
                (Transferable.HasValue ? 5 : 0);
            return available == 0 ? null :
                ((Required ?? 0) + (Preferred ?? 0) + (Transferable ?? 0)) * 100 / available;
        }
    }
}

internal static class TechnicalFit
{
    private static readonly string[][] Families =
    [
        ["PostgreSQL", "MySQL", "SQL Server"], ["AWS", "Azure", "GCP"],
        ["React", "Vue", "Angular"], ["Docker", "Podman"]
    ];

    public static Fit Assess(Job job, Editor profile, List<string> reasons, List<string> exclusions)
    {
        Requirements? parsed = null;
        if (job.RequirementsJson != null)
        {
            try { parsed = JsonSerializer.Deserialize<Requirements>(job.RequirementsJson, JsonSerializerOptions.Web); }
            catch (JsonException) { reasons.Add("Requisitos estruturados ilegíveis."); }
        }
        var requirements = parsed ?? new Requirements();
        var skills = profile.Skills.GroupBy(x => Ranking.Key(x.Name))
            .ToDictionary(g => g.Key, g => g.Max(x => x.Level));
        var projects = profile.Projects.Select(Ranking.Key).ToArray();
        decimal Credit(string name)
        {
            var key = Ranking.Key(name);
            if (skills.TryGetValue(key, out var level)) return level / 5m;
            if (projects.Any(x => Ranking.Contains(x, key) && new[] { "implementei", "desenvolvi", "implemented", "built" }
                .Any(verb => Ranking.Contains(x, verb))))
            {
                reasons.Add($"Prática inferida em projeto · {name}. Conferir profundidade.");
                return 0.2m;
            }
            var family = Families.FirstOrDefault(group => group.Any(x => Ranking.Key(x) == key));
            return family?.Max(x => skills.GetValueOrDefault(Ranking.Key(x))) / 10m ?? 0;
        }
        decimal? Component(string label, string[]? names, string[]? certificates, int limit, bool mandatory = false)
        {
            var credits = new List<decimal>();
            foreach (var name in (names ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).DistinctBy(Ranking.Key))
            {
                var credit = Credit(name);
                credits.Add(credit);
                reasons.Add($"{label} · {name} · {credit * 100:0}%");
            }
            foreach (var name in (certificates ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).DistinctBy(Ranking.Key))
            {
                var match = profile.Certifications.Any(x => Ranking.Key(x) == Ranking.Key(name));
                credits.Add(match ? 1 : 0);
                reasons.Add($"{label} · certificado {name} · {(match ? "cadastrado" : "não confirmado")}");
                if (mandatory && !match) exclusions.Add("Certificação obrigatória não confirmada.");
            }
            if (credits.Count != 0) return credits.Average() * limit;
            reasons.Add($"{label} · sem informação.");
            return null;
        }

        var preferred = requirements.Preferred;
        if (parsed == null && !string.IsNullOrWhiteSpace(job.Description))
        {
            var text = Ranking.Key(job.Description);
            preferred = profile.Skills.Select(x => x.Name).Where(x => Ranking.Contains(text, x)).ToArray();
            if (preferred.Length > 0) reasons.Add("Competências inferidas por menção na descrição. Obrigatoriedade desconhecida.");
        }
        return new(Component("Obrigatório", requirements.Required, requirements.MandatoryCertificates, 20, true),
            Component("Desejável", preferred, requirements.PreferredCertificates, 5),
            Component("Transferível", requirements.Transferable, null, 5), requirements.Years);
    }
}
