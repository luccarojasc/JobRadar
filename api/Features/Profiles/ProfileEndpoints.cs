using System.Text.Json;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Profiles;

public record Contact(string Name = "", string Email = "", string Phone = "", string City = "", string Links = "");
public record Availability(string Schedule = "", string Contracts = "", string WorkLanguages = "");
public record Locations(string Mode = "", string State = "", string Priority = "", string Region = "",
    int? Radius = null, bool Remote = false, bool International = false);
public record Salary(int? Current = null, int? Floor = null, int? Minimum = null, int? Target = null,
    int? Ideal = null, string ExceptionArea = "");
public record Rating(string Name, string Category, int Level);
public record Editor(Contact Contact, Availability Availability, string[] Experience, string[] Projects,
    string[] Education, string[] Certifications, string[] Languages, Rating[] Skills,
    Dictionary<string, int> Weights, Salary Salary, Locations Locations);

public static class ProfileEndpoints
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
    private static string Encode<T>(T value) => JsonSerializer.Serialize(value, Options);
    private static T Read<T>(string? json, T fallback) =>
        json == null ? fallback : JsonSerializer.Deserialize<T>(json, Options) ?? fallback;

    public static void MapProfile(this WebApplication app)
    {
        app.MapGet("/api/profile", Load);
        app.MapPut("/api/profile", Save);
    }

    private static async Task<Editor> Load(JobRadarDb db)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var p = await db.Profile.SingleOrDefaultAsync();
        var prefs = await db.Preferences.SingleOrDefaultAsync();
        var skills = await db.Skills.OrderBy(s => s.Category).ThenBy(s => s.DisplayName)
            .Select(s => new Rating(s.DisplayName, s.Category, s.Level)).ToArrayAsync();
        return new(Read(p?.ContactJson, new Contact()), Read(p?.AvailabilityJson, new Availability()),
            Read<string[]>(p?.ExperienceJson, []), Read<string[]>(p?.ProjectsJson, []),
            Read<string[]>(p?.EducationJson, []), Read<string[]>(p?.CertificationsJson, []),
            Read<string[]>(p?.LanguagesJson, []), skills, Read<Dictionary<string, int>>(prefs?.AreaWeightsJson, []),
            Read(prefs?.SalaryRulesJson, new Salary()), Read(prefs?.LocationRulesJson, new Locations()));
    }

    private static bool Label(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 100;
    private static string Key(string name) => name.Trim().Normalize().ToUpperInvariant();

    public static string? Validate(Editor e)
    {
        if (e is not { Contact: {} c, Availability: {} a, Locations: {} l, Salary: {} s, Weights: {}, Skills: {} })
            return "Perfil incompleto.";
        string[] fields = [c.Name, c.Email, c.Phone, c.City, c.Links, a.Schedule, a.Contracts,
            a.WorkLanguages, l.State, l.Priority, l.Region, s.ExceptionArea];
        if (fields.Any(x => x == null || x.Length > 500) || l.Radius is < 0 or > 20000 ||
            l.Mode is not ("" or "Híbrido" or "Remoto" or "Presencial"))
            return "Confira os dados pessoais e a localização.";
        foreach (var list in new[] { e.Experience, e.Projects, e.Education, e.Certifications, e.Languages })
            if (list == null || list.Length > 100 || list.Any(x => string.IsNullOrWhiteSpace(x) || x.Length > 4000))
                return "Preencha ou remova as entradas em branco. Use até 100 entradas por seção.";
        if (e.Skills.Length > 500 || e.Skills.Any(x => x == null || !Label(x.Name) ||
            !Label(x.Category) || x.Level is < 0 or > 5) ||
            e.Skills.DistinctBy(x => Key(x.Name)).Count() != e.Skills.Length)
            return "Use até 500 competências únicas, com grupo e nível de 0 a 5.";
        if (e.Weights.Count > 50 || e.Weights.Any(x => !Label(x.Key) || x.Value is < 0 or > 100) ||
            e.Weights.Keys.DistinctBy(Key).Count() != e.Weights.Count ||
            (e.Weights.Count > 0 && e.Weights.Values.Sum() != 100))
            return "Use até 50 áreas únicas com pesos que somem 100%.";
        int?[] amounts = [s.Floor, s.Minimum, s.Target, s.Ideal];
        var defined = amounts.OfType<int>();
        if (s.Current < 0 || defined.Any(x => x < 0) || !defined.SequenceEqual(defined.Order()))
            return "Use valores positivos ou zero em ordem crescente do piso ao ideal.";
        return null;
    }

    private static async Task<IResult> Save(Editor e, JobRadarDb db)
    {
        if (Validate(e) is string error) return Results.BadRequest(error);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var profile = new Profile
        {
            Id = 1, ContactJson = Encode(e.Contact), AvailabilityJson = Encode(e.Availability),
            ExperienceJson = Encode(e.Experience), ProjectsJson = Encode(e.Projects),
            EducationJson = Encode(e.Education), CertificationsJson = Encode(e.Certifications),
            LanguagesJson = Encode(e.Languages)
        };
        if (await db.Profile.AnyAsync()) db.Profile.Update(profile);
        else db.Profile.Add(profile);

        var prefs = await db.Preferences.SingleOrDefaultAsync();
        if (prefs == null)
        {
            prefs = new Preferences
            {
                Id = 1, Theme = "Light", PageSize = 20, ReportingPeriod = "Last30Days",
                TimeZoneId = "America/Sao_Paulo", AreaWeightsJson = "{}", SalaryRulesJson = "{}", LocationRulesJson = "{}"
            };
            db.Preferences.Add(prefs);
        }
        prefs.AreaWeightsJson = Encode(e.Weights);
        prefs.SalaryRulesJson = Encode(e.Salary);
        prefs.LocationRulesJson = Encode(e.Locations);
        await db.Skills.ExecuteDeleteAsync();
        db.Skills.AddRange(e.Skills.Select(x => new Skill
        {
            SkillKey = Key(x.Name), DisplayName = x.Name.Trim(), Category = x.Category.Trim(), Level = x.Level
        }));
        await db.Jobs.Where(j => j.ClosedAt == null).ExecuteUpdateAsync(set => set
            .SetProperty(j => j.ScoredAt, (DateTime?)null).SetProperty(j => j.OverallScore, (decimal?)null)
            .SetProperty(j => j.TechnicalPercent, (decimal?)null).SetProperty(j => j.BreakdownJson, (string?)null)
            .SetProperty(j => j.ScoringVersion, (string?)null));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Results.NoContent();
    }
}
