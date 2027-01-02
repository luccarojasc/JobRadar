using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Applications;

public static class NotesEndpoints
{
    public record Edit(string? Text, string? ExpectedText);

    public static void MapNotes(this WebApplication app)
    {
        app.MapGet("/api/jobs/{id:int}/notes", async Task<IResult> (int id, JobRadarDb db, CancellationToken ct) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var job = await db.Jobs.Where(j => j.Id == id).Select(j => new { j.Note }).SingleOrDefaultAsync(ct);
            if (job == null) return Results.NotFound();
            var application = await db.Applications.Where(a => a.JobId == id)
                .Select(a => new { a.Note, a.SubmittedAt }).SingleOrDefaultAsync(ct);
            var history = await db.StageChanges.Where(e => e.JobId == id).OrderByDescending(e => e.Id)
                .Select(e => new { e.Id, e.Stage, e.AtUtc }).ToArrayAsync(ct);
            return Results.Ok(new
            {
                jobNote = job.Note ?? "",
                applicationNote = application == null ? null : application.Note ?? "",
                stage = application == null ? null : (history.FirstOrDefault()?.Stage ??
                    (application.SubmittedAt.HasValue ? Stage.Submitted : Stage.Saved)).ToString(),
                history = history.Select(e => new { e.Id, Stage = e.Stage.ToString(), e.AtUtc })
            });
        });
        app.MapPut("/api/jobs/{id:int}/notes/{kind}", Save);
    }

    private static async Task<IResult> Save(int id, string kind, Edit input, JobRadarDb db, CancellationToken ct)
    {
        if (kind is not ("job" or "application") || input.Text == null || input.ExpectedText == null ||
            input.Text.Length > 8000 || input.ExpectedText.Length > 8000 || input.Text.Contains('\0'))
            return Results.BadRequest();

        var note = string.IsNullOrWhiteSpace(input.Text) ? null : input.Text;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        int affected;
        bool exists;
        if (kind == "job")
        {
            var target = db.Jobs.Where(j => j.Id == id);
            affected = await target.Where(j => (j.Note ?? "") == input.ExpectedText)
                .ExecuteUpdateAsync(s => s.SetProperty(j => j.Note, note), ct);
            exists = affected > 0 || await target.AnyAsync(ct);
        }
        else
        {
            var target = db.Applications.Where(a => a.JobId == id);
            affected = await target.Where(a => (a.Note ?? "") == input.ExpectedText)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.Note, note), ct);
            exists = affected > 0 || await target.AnyAsync(ct);
        }
        if (!exists) return Results.NotFound();
        if (affected == 0) return Results.Conflict();
        await tx.CommitAsync(ct);
        return Results.Ok(new { text = note ?? "" });
    }
}
