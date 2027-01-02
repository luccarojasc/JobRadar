using JobRadar.Api.Features.Exports;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Applications;

public static class BoardEndpoints
{
    public record Move(string? Stage, int? ExpectedEvent, bool ConfirmSubmission);

    public static void MapApplicationBoard(this WebApplication app)
    {
        app.MapGet("/api/applications", (JobRadarDb db, CancellationToken ct) => Read(db, ct));
        app.MapGet("/api/applications/csv", (JobRadarDb db, CancellationToken ct) => Read(db, ct, export: true));
        app.MapPut("/api/applications/{id:int}/stage", MoveCard);
    }

    private static async Task<IResult> Read(JobRadarDb db, CancellationToken ct, bool export = false)
    {
        var rows = await (from application in db.Applications.AsNoTracking()
                          join job in db.Jobs on application.JobId equals job.Id
                          join company in db.Companies on job.CompanyId equals company.Id
                          where job.DiscardedAt == null || application.SubmittedAt != null
                          orderby job.Id descending
                          select new
                          {
                              job.Id, job.Title, Company = company.Name, job.ClosedAt, application.SubmittedAt, application.FirstReplyAt, job.ApplyUrl,
                              Latest = db.StageChanges.Where(e => e.JobId == job.Id)
                                  .OrderByDescending(e => e.Id).Select(e => new { e.Id, e.Stage }).FirstOrDefault()
                          }).ToListAsync(ct);
        var items = rows.Select(row => new { row.Id, row.Title, row.Company, row.ClosedAt, row.SubmittedAt,
            row.FirstReplyAt, row.ApplyUrl,
            Stage = (row.Latest?.Stage ?? (row.SubmittedAt.HasValue ? Stage.Submitted : Stage.Saved)).ToString(),
            EventId = row.Latest?.Id });
        if (!export) return Results.Ok(items);
        return Csv.Download("candidaturas.csv",
            ["ID da vaga", "Vaga", "Empresa", "Etapa", "Envio (UTC)", "Primeira resposta efetiva (UTC)",
             "Encerramento do anúncio (UTC)", "Link original"],
            items.Select(row => new object?[] { row.Id, row.Title, row.Company, row.Stage,
                row.SubmittedAt, row.FirstReplyAt, row.ClosedAt, row.ApplyUrl }));
    }

    private static async Task<IResult> MoveCard(int id, Move request, JobRadarDb db, TimeProvider clock, CancellationToken ct)
    {
        if (!Enum.TryParse<Stage>(request.Stage, out var target) || request.Stage != target.ToString())
            return Results.BadRequest();

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var application = await db.Applications.SingleOrDefaultAsync(a => a.JobId == id, ct);
        if (application == null || (application.SubmittedAt == null &&
            !await db.Jobs.AnyAsync(j => j.Id == id && j.DiscardedAt == null, ct))) return Results.NotFound();

        var latest = await db.StageChanges.Where(e => e.JobId == id).OrderByDescending(e => e.Id).FirstOrDefaultAsync(ct);
        if (latest?.Id != request.ExpectedEvent) return Results.Conflict();
        var current = latest?.Stage ?? (application.SubmittedAt.HasValue ? Stage.Submitted : Stage.Saved);
        if (current == target) return Results.NoContent();

        var now = clock.GetUtcNow().UtcDateTime;
        var impliesSubmission = target is >= Stage.Submitted and <= Stage.Rejected or Stage.NoReply;
        var registerSubmission = impliesSubmission && application.SubmittedAt == null;
        if (registerSubmission)
        {
            if (!request.ConfirmSubmission)
                return Results.Json(new { code = "confirmSubmission" }, statusCode: 422);
            application.SubmittedAt = now;
            db.StageChanges.Add(new StageChange { JobId = id, Stage = Stage.Submitted, AtUtc = now });
        }
        if (!registerSubmission || target != Stage.Submitted)
            db.StageChanges.Add(new StageChange { JobId = id, Stage = target, AtUtc = now });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }
}
