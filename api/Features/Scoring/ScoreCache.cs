using System.Text.Json;
using JobRadar.Api.Features.Profiles;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Scoring;

public static class ScoreCache
{
    private const string Version = "1-preview";

    public static async Task<Editor?> Current(JobRadarDb db) =>
        await db.Profile.AnyAsync() ? await ProfileEndpoints.ReadEditor(db) : null;

    public static Result Apply(Job job, Editor profile, DateTime now)
    {
        var result = Ranking.Evaluate(job, profile);
        job.OverallScore = result.Overall;
        job.TechnicalPercent = result.Technical;
        job.BreakdownJson = JsonSerializer.Serialize(result, JsonSerializerOptions.Web);
        job.ScoredAt = now;
        job.ScoringVersion = Version;
        return result;
    }

    public static async Task Refresh(JobRadarDb db, Editor profile, bool all)
    {
        var now = DateTime.UtcNow;
        var jobs = db.Jobs.Where(j => j.ClosedAt == null && j.DiscardedAt == null);
        if (!all) jobs = jobs.Where(j => j.ScoringVersion != Version || j.ScoredAt == null);
        foreach (var job in await jobs.ToListAsync()) Apply(job, profile, now);
        await db.SaveChangesAsync();
    }

    public static async Task OnStartup(JobRadarDb db)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        if (await Current(db) is { } profile) await Refresh(db, profile, false);
        await transaction.CommitAsync();
    }

    public static void MapScores(this WebApplication app)
    {
        app.MapGet("/api/jobs/{id:int}/score", async (int id, JobRadarDb db) =>
        {
            var row = await db.Jobs.Where(j => j.Id == id && j.DiscardedAt == null)
                .Select(j => new { j.BreakdownJson, j.ScoringVersion, j.ScoredAt }).SingleOrDefaultAsync();
            if (row == null) return Results.NotFound();
            if (row.BreakdownJson == null) return Results.NoContent();
            return Results.Ok(new { row.ScoringVersion, row.ScoredAt,
                score = JsonSerializer.Deserialize<Result>(row.BreakdownJson, JsonSerializerOptions.Web) });
        });
    }
}
