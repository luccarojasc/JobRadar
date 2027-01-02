using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Profiles;

public static class AnswerEndpoints
{
    public record Draft(string? Prompt, string? Language, string? Text);

    public static void MapAnswers(this WebApplication app)
    {
        var group = app.MapGroup("/api/answers");
        group.MapGet("/", async (JobRadarDb db, CancellationToken ct) =>
            await db.AnswerTemplates.AsNoTracking().OrderBy(a => a.Prompt).ThenBy(a => a.Id).ToArrayAsync(ct));
        group.MapPost("/", (Draft draft, JobRadarDb db, CancellationToken ct) => Save(null, draft, db, ct));
        group.MapPut("/{id:int}", (int id, Draft draft, JobRadarDb db, CancellationToken ct) => Save(id, draft, db, ct));
        group.MapDelete("/{id:int}", async (int id, JobRadarDb db, CancellationToken ct) =>
            await db.AnswerTemplates.Where(a => a.Id == id).ExecuteDeleteAsync(ct) == 1
                ? Results.NoContent() : Results.NotFound());
    }

    private static async Task<IResult> Save(int? id, Draft draft, JobRadarDb db, CancellationToken ct)
    {
        var prompt = draft.Prompt?.Trim();
        var text = draft.Text;
        var language = draft.Language;
        if (string.IsNullOrEmpty(prompt) || prompt.Length > 250 || prompt.Any(char.IsControl) ||
            string.IsNullOrWhiteSpace(text) || text.Length > 8000 || text.Contains('\0') ||
            language is not ("pt" or "en"))
            return Results.BadRequest();

        if (id == null)
        {
            var answer = new AnswerTemplate { Prompt = prompt, Language = language, Text = text };
            db.AnswerTemplates.Add(answer);
            await db.SaveChangesAsync(ct);
            return Results.Ok(answer);
        }

        var updated = await db.AnswerTemplates.Where(a => a.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.Prompt, prompt)
                .SetProperty(a => a.Language, language).SetProperty(a => a.Text, text), ct);
        return updated == 1 ? Results.NoContent() : Results.NotFound();
    }
}
