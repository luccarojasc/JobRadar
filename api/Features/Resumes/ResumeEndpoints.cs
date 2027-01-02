using System.Text.Json;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Resumes;

public static class ResumeEndpoints
{
    public record Selection(string Area, string Language);
    public record Draft(string Area, string Language, string Latex, string? Revision);
    public record ReviewInput(int JobId, string Area, string Language, bool FocusSkills = false);
    public record ExportInput(ReviewInput Review, string Revision, string PreviewHash);
    private record Content(string Latex);

    public static void MapResumes(this WebApplication app)
    {
        var group = app.MapGroup("/api/resumes");
        group.MapGet("/", async (JobRadarDb db, CancellationToken ct) =>
            await db.ResumeBases.OrderBy(r => r.Area).ThenBy(r => r.Language)
                .Select(r => new { r.Area, r.Language, Revision = r.TemplateKey }).ToArrayAsync(ct));
        group.MapPost("/select", Select);
        group.MapPost("/review", Review);
        group.MapPost("/pdf", Export);
        group.MapPut("/", Save);
        group.MapDelete("/{revision:guid}", async (Guid revision, JobRadarDb db, CancellationToken ct) =>
        {
            var key = revision.ToString("D");
            var deleted = await db.ResumeBases.Where(r => r.TemplateKey == key).ExecuteDeleteAsync(ct);
            return deleted == 1 ? Results.NoContent() : Results.Conflict();
        });
    }

    private static string Key(string area) => area.Trim().Normalize().ToUpperInvariant();

    private static string? Language(string? language) => language?.Trim().ToLowerInvariant() switch
    {
        "pt" or "pt-br" or "pt-pt" or "português" or "portugues" or "portuguese" => "pt",
        "en" or "en-us" or "en-gb" or "english" or "inglês" or "ingles" => "en",
        _ => null
    };

    // SQLite's default case folding is ASCII-only. Compare normalized area names locally.
    private static async Task<ResumeBase?> Find(JobRadarDb db, string area, string language, CancellationToken ct)
    {
        var key = Key(area);
        var candidates = await db.ResumeBases.Where(r => r.Language == language)
            .Select(r => new { r.Id, r.Area }).ToListAsync(ct);
        var match = candidates.SingleOrDefault(r => Key(r.Area) == key);
        return match == null ? null : await db.ResumeBases.SingleAsync(r => r.Id == match.Id, ct);
    }

    private static async Task<IResult> Select(Selection input, JobRadarDb db, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Area) || input.Area.Length > 100 ||
            Language(input.Language) is not { } language) return Results.BadRequest();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var row = await Find(db, input.Area, language, ct);
        if (row == null) return Results.NotFound();
        var content = JsonSerializer.Deserialize<Content>(row.BaseContentJson)!;
        return Results.Ok(new Draft(row.Area, row.Language, content.Latex, row.TemplateKey));
    }

    private static Task<IResult> Review(ReviewInput input, JobRadarDb db, CancellationToken ct) =>
        Prepare(input, db, ct, null);

    private static Task<IResult> Export(ExportInput input, JobRadarDb db, CancellationToken ct) =>
        input.Review == null ? Task.FromResult(Results.BadRequest()) : Prepare(input.Review, db, ct, input);

    private static async Task<IResult> Prepare(ReviewInput input, JobRadarDb db, CancellationToken ct, ExportInput? export)
    {
        if (string.IsNullOrWhiteSpace(input.Area) || input.Area.Length > 100 ||
            Language(input.Language) is not { } language) return Results.BadRequest();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var job = await db.Jobs.AsNoTracking().Where(j => j.Id == input.JobId && j.DiscardedAt == null &&
            j.ClosedAt == null).Select(j => new { j.Title, j.Description }).SingleOrDefaultAsync(ct);
        if (job == null) return Results.NotFound();
        var row = await Find(db, input.Area, language, ct);
        if (row == null) return Results.Conflict();
        var original = JsonSerializer.Deserialize<Content>(row.BaseContentJson)!.Latex;
        var preview = ResumeReview.Build(original, job.Title + " " + job.Description, input.FocusSkills);
        if (preview == null) return Results.UnprocessableEntity();
        var previewHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(preview.Latex)));
        await tx.CommitAsync(ct);
        if (export != null)
        {
            if (export.Revision != row.TemplateKey || export.PreviewHash != previewHash) return Results.Conflict();
            return await ResumePdf.Export(preview.Latex, ct);
        }
        return Results.Ok(new { row.Area, row.Language, revision = row.TemplateKey, original, previewHash,
            preview.Latex, preview.Changes });
    }

    private static async Task<IResult> Save(Draft input, JobRadarDb db, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Area) || input.Area.Length > 100 || input.Area.Any(char.IsControl) ||
            Language(input.Language) is not { } language || string.IsNullOrWhiteSpace(input.Latex) ||
            input.Latex.Length > 250000 || input.Latex.Contains('\0')) return Results.BadRequest();

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var row = await Find(db, input.Area, language, ct);
        if (row?.TemplateKey != input.Revision) return Results.Conflict();

        // An opaque local key identifies this exact revision. Never resolve input as a file path.
        var revision = Guid.NewGuid().ToString("D");
        var json = JsonSerializer.Serialize(new Content(input.Latex));
        if (row == null)
        {
            row = new ResumeBase { Area = input.Area.Trim().Normalize(), Language = language,
                TemplateKey = revision, BaseContentJson = json };
            db.ResumeBases.Add(row);
        }
        else
        {
            row.TemplateKey = revision;
            row.BaseContentJson = json;
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.Ok(new { row.Area, row.Language, revision });
    }
}
