using System.Text.Json;
using JobRadar.Api.Features.Profiles;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Transfer;

public static class LocalDataEndpoints
{
    private const int Limit = 25 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectRequiredConstructorParameters = true
    };

    public record Package(int Version, Company[] Companies, Source[] Sources, Job[] Jobs, Listing[] Listings,
        Application[] Applications, StageChange[] StageChanges, Profile[] Profile, Skill[] Skills,
        Preferences[] Preferences, ResumeBase[] ResumeBases, AnswerTemplate[] AnswerTemplates);

    public static void MapLocalData(this WebApplication app)
    {
        app.MapGet("/api/local-data/export", Export);
        app.MapPost("/api/local-data/import", Import);
    }

    private static async Task<IResult> Export(JobRadarDb db, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var sources = await db.Sources.AsNoTracking().OrderBy(s => s.Id).ToArrayAsync(ct);
        foreach (var source in sources) source.Cursor = null;
        var data = new Package(1,
            await db.Companies.AsNoTracking().OrderBy(x => x.Id).ToArrayAsync(ct), sources,
            await db.Jobs.AsNoTracking().OrderBy(x => x.Id).ToArrayAsync(ct),
            await db.Listings.AsNoTracking().OrderBy(x => x.Id).ToArrayAsync(ct),
            await db.Applications.AsNoTracking().OrderBy(x => x.JobId).ToArrayAsync(ct),
            await db.StageChanges.AsNoTracking().OrderBy(x => x.Id).ToArrayAsync(ct),
            await db.Profile.AsNoTracking().ToArrayAsync(ct),
            await db.Skills.AsNoTracking().OrderBy(x => x.SkillKey).ToArrayAsync(ct),
            await db.Preferences.AsNoTracking().ToArrayAsync(ct),
            await db.ResumeBases.AsNoTracking().OrderBy(x => x.Id).ToArrayAsync(ct),
            await db.AnswerTemplates.AsNoTracking().OrderBy(x => x.Id).ToArrayAsync(ct));
        var bytes = JsonSerializer.SerializeToUtf8Bytes(data, Json);
        return bytes.Length > Limit ? Error("size", 413) :
            Results.File(bytes, "application/json", "jobradar-dados.json");
    }

    private static async Task<IResult> Import(HttpRequest request, JobRadarDb db, CancellationToken ct)
    {
        if (!request.HasJsonContentType()) return Error("format", 415);
        if (request.ContentLength > Limit) return Error("size", 413);
        Package? data;
        try
        {
            using var bytes = new MemoryStream();
            var buffer = new byte[65536];
            int read;
            while ((read = await request.Body.ReadAsync(buffer, ct)) > 0)
            {
                if (bytes.Length + read > Limit) return Error("size", 413);
                bytes.Write(buffer, 0, read);
            }
            bytes.Position = 0;
            data = await JsonSerializer.DeserializeAsync<Package>(bytes, Json, ct);
            if (data?.Version != 1 || !Valid(data)) return Error("format", 400);

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            if (await db.Jobs.AnyAsync(ct) || await db.Profile.AnyAsync(ct) || await db.Skills.AnyAsync(ct) ||
                await db.Companies.AnyAsync(ct) || await db.Sources.AnyAsync(ct) ||
                await db.ResumeBases.AnyAsync(ct) || await db.AnswerTemplates.AnyAsync(ct))
                return Error("occupied", 409);

            await db.Preferences.ExecuteDeleteAsync(ct);
            db.AddRange(data.Companies);
            db.AddRange(data.Sources);
            db.AddRange(data.Jobs);
            db.AddRange(data.Listings);
            db.AddRange(data.Applications);
            db.AddRange(data.StageChanges);
            db.AddRange(data.Profile);
            db.AddRange(data.Skills);
            db.AddRange(data.Preferences);
            db.AddRange(data.ResumeBases);
            db.AddRange(data.AnswerTemplates);
            await db.SaveChangesAsync(ct);
            if (ProfileEndpoints.Validate(await ProfileEndpoints.ReadEditor(db)) != null)
                return Error("format", 400);
            await transaction.CommitAsync(ct);
            return Results.Ok(new { jobs = data.Jobs.Length, applications = data.Applications.Length });
        }
        catch (Exception e) when (e is JsonException or DbUpdateException or InvalidOperationException or ArgumentException)
        {
            return Error("format", 400);
        }
    }

    private static bool All<T>(T[]? values) where T : class => values != null && values.All(value => value != null);

    private static bool Valid(Package data)
    {
        if (!All(data.Companies) || !All(data.Sources) || !All(data.Jobs) || !All(data.Listings) ||
            !All(data.Applications) || !All(data.StageChanges) || !All(data.Profile) || !All(data.Skills) ||
            !All(data.Preferences) || !All(data.ResumeBases) || !All(data.AnswerTemplates)) return false;
        if (data.Companies.Any(x => x.Id <= 0) || data.Sources.Any(x => x.Id <= 0 || x.Cursor != null) ||
            data.Jobs.Any(x => x.Id <= 0 || x.PreviousJobId == x.Id) || data.Listings.Any(x => x.Id <= 0) ||
            data.StageChanges.Any(x => x.Id <= 0 || !Enum.IsDefined(x.Stage)) ||
            data.Profile.Any(x => x.Id != 1) || data.Preferences.Any(x => x.Id != 1) ||
            data.ResumeBases.Any(x => x.Id <= 0) || data.AnswerTemplates.Any(x => x.Id <= 0))
            return false;

        foreach (var resume in data.ResumeBases)
        {
            using var content = JsonDocument.Parse(resume.BaseContentJson);
            if (content.RootElement.ValueKind != JsonValueKind.Object ||
                !content.RootElement.TryGetProperty("Latex", out var latex) || latex.ValueKind != JsonValueKind.String ||
                !Guid.TryParseExact(resume.TemplateKey, "D", out _) || resume.Language is not ("pt" or "en") ||
                string.IsNullOrWhiteSpace(resume.Area)) return false;
        }
        return data.ResumeBases.Select(r => r.TemplateKey).Distinct().Count() == data.ResumeBases.Length &&
            data.ResumeBases.Select(r => (r.Area.Trim().Normalize().ToUpperInvariant(), r.Language)).Distinct().Count() ==
                data.ResumeBases.Length;
    }

    private static IResult Error(string code, int status) => Results.Json(new { code }, statusCode: status);
}
