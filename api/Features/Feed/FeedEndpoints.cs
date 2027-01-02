using JobRadar.Api.Features.Exports;
using JobRadar.Api.Features.Aggregators;
using JobRadar.Api.Features.Adzuna;
using System.Text.Json;
using JobRadar.Api.Features.Scoring;
using JobRadar.Api.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Feed;

public static class FeedEndpoints
{
    public record Search(string? Keyword, string? Company, string? Area, string? Location,
        string? Mode, string? Track, int Page = 1, bool Unread = false);
    public record Size(int PageSize);
    private record Candidate(int Id, string Track, string? Area, string? Mode, double? Score, bool Saved, int? PreviousId);

    public static void MapFeed(this WebApplication app)
    {
        app.MapPost("/api/feed", (Search input, JobRadarDb db, CancellationToken ct) => List(input, db, ct));
        app.MapPost("/api/feed/csv", (Search input, JobRadarDb db, CancellationToken ct) => List(input, db, ct, export: true));
        app.MapPut("/api/feed/size", SetSize);
        app.MapPost("/api/jobs/{id:int}/open", Open);
    }

    private static async Task<IResult> SetSize(Size input, JobRadarDb db)
    {
        if (input.PageSize is not (10 or 20 or 25 or 50)) return Results.BadRequest();
        await using var tx = await db.Database.BeginTransactionAsync();
        var prefs = await db.Preferences.SingleOrDefaultAsync();
        if (prefs == null)
        {
            prefs = new Preferences
            {
                Id = 1, Theme = "Light", PageSize = input.PageSize, ReportingPeriod = "Last30Days",
                TimeZoneId = "America/Sao_Paulo", AreaWeightsJson = "{}", SalaryRulesJson = "{}", LocationRulesJson = "{}"
            };
            db.Preferences.Add(prefs);
        }
        prefs.PageSize = input.PageSize;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> List(Search input, JobRadarDb db, CancellationToken ct, bool export = false)
    {
        var track = input.Track ?? "Principal";
        if (track is not ("Principal" or "Pleno" or "Revisar" or "Desenvolvimento" or "Salvas") ||
            input.Page < 1 || new[] { input.Keyword, input.Company, input.Area, input.Location, input.Mode }
                .Any(x => x?.Length > 160)) return Results.BadRequest();

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var connection = (SqliteConnection)db.Database.GetDbConnection();
        connection.CreateFunction<string?, string>("fold", Ranking.Key, isDeterministic: true);
        var size = await db.Preferences.Select(x => (int?)x.PageSize).SingleOrDefaultAsync(ct) ?? 20;
        var keyword = Ranking.Key(input.Keyword);
        var company = Ranking.Key(input.Company);
        var location = Ranking.Key(input.Location);
        var area = Ranking.Key(input.Area);
        var mode = Ranking.Key(input.Mode);
        var query = db.Database.SqlQuery<Candidate>($"""
            SELECT j.Id, coalesce(json_extract(j.BreakdownJson,'$.track'),'Revisar') AS Track,
                coalesce(json_extract(j.BreakdownJson,'$.matchedArea'),j.Area) AS Area,
                CASE fold(j.WorkMode)
                  WHEN 'HYBRID' THEN 'Híbrido' WHEN 'HIBRIDO' THEN 'Híbrido'
                  WHEN 'REMOTE' THEN 'Remoto' WHEN 'REMOTO' THEN 'Remoto'
                  WHEN 'ON-SITE' THEN 'Presencial' WHEN 'ONSITE' THEN 'Presencial'
                  ELSE j.WorkMode END AS Mode,
                EXISTS(SELECT 1 FROM Applications active WHERE active.JobId=j.Id AND active.SubmittedAt IS NULL
                    AND (SELECT s.Stage FROM StageChanges s WHERE s.JobId=j.Id ORDER BY s.Id DESC LIMIT 1)='Saved') AS Saved,
                CAST(j.OverallScore AS REAL) AS Score,
                (SELECT a.JobId FROM Applications a JOIN Jobs prior ON prior.Id=a.JobId
                 WHERE prior.CompanyId=j.CompanyId AND prior.Id<>j.Id AND a.SubmittedAt IS NOT NULL
                 ORDER BY a.SubmittedAt DESC, a.JobId DESC LIMIT 1) AS PreviousId
            FROM Jobs j JOIN Companies c ON c.Id=j.CompanyId
            WHERE j.ClosedAt IS NULL AND j.DiscardedAt IS NULL
              AND coalesce(json_extract(j.BreakdownJson,'$.eligible'),1)=1
              AND ({!input.Unread} OR j.ViewedAt IS NULL)
              AND ({keyword}='' OR instr(fold(j.Title),{keyword}) OR instr(fold(j.Description),{keyword}))
              AND instr(fold(c.Name),{company}) AND instr(fold(j.Location),{location})
              AND instr(fold(coalesce(json_extract(j.BreakdownJson,'$.matchedArea'),j.Area)),{area})
              AND instr(fold(Mode),{mode})
            """);
        if (export)
        {
            var selected = await (from item in query
                                  join job in db.Jobs on item.Id equals job.Id
                                  join employer in db.Companies on job.CompanyId equals employer.Id
                                  where track == "Salvas" ? item.Saved : item.Track == track
                                  orderby item.Score descending, job.FirstSeenAt descending, job.Id descending
                                  select new
                                  {
                                      job.Id, job.Title, employer.Name, item.Area, item.Mode, job.Location,
                                      job.OverallScore, job.TechnicalPercent, job.SalaryMinMinor, job.SalaryMaxMinor,
                                      job.Currency, job.PayPeriod, job.FirstSeenAt, job.ApplyUrl
                                  }).ToListAsync(ct);
            return Csv.Download("vagas.csv",
                ["ID", "Vaga", "Empresa", "Área", "Modalidade", "Localização", "Nota geral", "Nota técnica (%)",
                 "Salário mínimo (unidade menor)", "Salário máximo (unidade menor)", "Moeda", "Período salarial",
                 "Primeira coleta (UTC)", "Link original"],
                selected.Select(row => new object?[] { row.Id, row.Title, row.Name, row.Area, row.Mode, row.Location,
                    row.OverallScore, row.TechnicalPercent, row.SalaryMinMinor, row.SalaryMaxMinor, row.Currency,
                    row.PayPeriod, row.FirstSeenAt, row.ApplyUrl }));
        }
        var counts = await query.GroupBy(x => x.Track).Select(g => new { Track = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Track, x => x.Count, ct);
        counts["Salvas"] = await query.CountAsync(x => x.Saved, ct);
        var total = counts.GetValueOrDefault(track);
        var page = Math.Min(input.Page, Math.Max(1, (int)Math.Ceiling(total / (double)size)));
        var rows = from item in query
                   join job in db.Jobs on item.Id equals job.Id
                   join companyRow in db.Companies on job.CompanyId equals companyRow.Id
                   join previous in db.Jobs on item.PreviousId equals previous.Id into history
                   from other in history.DefaultIfEmpty()
                   join application in db.Applications on item.PreviousId equals application.JobId into submissions
                   from submitted in submissions.DefaultIfEmpty()
                   where track == "Salvas" ? item.Saved : item.Track == track
                   orderby item.Score descending, job.FirstSeenAt descending, job.Id descending
                   select new
                   {
                       job.Id, job.Title, item.Saved, Company = companyRow.Name, item.Area, item.Mode, job.Location,
                       job.OverallScore, job.TechnicalPercent, job.SalaryMinMinor, job.SalaryMaxMinor,
                       job.Currency, job.PayPeriod, job.GrossMonthlyBrlMinCents, job.GrossMonthlyBrlMaxCents,
                       Remotive = (from listing in db.Listings
                                   join source in db.Sources on listing.SourceId equals source.Id
                                   where listing.JobId == job.Id && listing.ClosedAt == null && source.SourceKey == Remotive.Key
                                   select new { listing.OriginalUrl, listing.PublishedAt, listing.LastSeenAt }).FirstOrDefault(),
                       Adzuna = (from listing in db.Listings
                                 join source in db.Sources on listing.SourceId equals source.Id
                                 where listing.JobId == job.Id && listing.ClosedAt == null && source.SourceKey == AdzunaImport.SourceKey
                                 select listing.OriginalUrl).FirstOrDefault(),
                       Viewed = job.ViewedAt != null,
                       Previous = item.PreviousId == null ? null :
                           new { other!.Title, submitted!.SubmittedAt, other.ClosedAt }
                   };
        var items = await rows.Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return Results.Ok(new { page, size, total, counts, items });
    }

    private static async Task<IResult> Open(int id, JobRadarDb db, TimeProvider clock)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        var job = await db.Jobs.SingleOrDefaultAsync(j => j.Id == id && j.ClosedAt == null && j.DiscardedAt == null);
        if (job == null) return Results.NotFound();
        var score = job.BreakdownJson == null ? null :
            JsonSerializer.Deserialize<Result>(job.BreakdownJson, JsonSerializerOptions.Web);
        if (score?.Eligible == false) return Results.NotFound();
        var company = await db.Companies.Where(c => c.Id == job.CompanyId).Select(c => c.Name).SingleAsync();
        var submittedAt = await db.Applications.Where(a => a.JobId == id)
            .Select(a => a.SubmittedAt).SingleOrDefaultAsync();
        var previous = await (from application in db.Applications
                              join prior in db.Jobs on application.JobId equals prior.Id
                              where prior.CompanyId == job.CompanyId && prior.Id != id && application.SubmittedAt != null
                              orderby application.SubmittedAt descending, prior.Id descending
                              select new { prior.Title, application.SubmittedAt, prior.ClosedAt }).FirstOrDefaultAsync();
        job.ViewedAt ??= clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Results.Ok(new { job.Title, Company = company, Area = score?.MatchedArea ?? job.Area, job.Description, job.ApplyUrl, job.Contract, job.WorkLanguage, job.ViewedAt, submittedAt, previous, score });
    }
}
