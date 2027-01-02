using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Dashboard;

public static class DashboardEndpoints
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    private sealed record Counts(int NewToday, int Priority, int Unread, int Ready, int SubmittedThisWeek,
        int Active, int SubmittedInPeriod, int RepliedInPeriod);

    public static void MapDashboard(this WebApplication app) => app.MapGet("/api/dashboard", Read);

    private static DateTime Midnight(DateOnly day) =>
        TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), Zone);

    private static async Task<IResult> Read(int? days, JobRadarDb db, TimeProvider clock, CancellationToken ct)
    {
        var period = days ?? 30;
        if (period is not (7 or 30 or 90)) return Results.BadRequest();
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Zone).DateTime);
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var todayUtc = Midnight(today);
        var weekUtc = Midnight(monday);
        var start = today.AddDays(1 - period);
        var startUtc = Midnight(start);
        var endUtc = Midnight(today.AddDays(1));
        var asOf = now.UtcDateTime;
        var counts = await db.Database.SqlQuery<Counts>($"""
            WITH Visible AS (
                SELECT * FROM Jobs WHERE ClosedAt IS NULL AND DiscardedAt IS NULL
                  AND coalesce(json_extract(BreakdownJson,'$.eligible'),1)=1
            ), Tracked AS (
                SELECT a.*, j.ClosedAt, j.DiscardedAt,
                    coalesce((SELECT Stage FROM StageChanges WHERE JobId=a.JobId ORDER BY Id DESC LIMIT 1),
                        CASE WHEN a.SubmittedAt IS NULL THEN 'Saved' ELSE 'Submitted' END) AS CurrentStage
                FROM Applications a JOIN Jobs j ON j.Id=a.JobId
            ), Cohort AS (
                SELECT FirstReplyAt FROM Tracked WHERE SubmittedAt >= {startUtc} AND SubmittedAt < {endUtc}
                    AND SubmittedAt <= {asOf}
            )
            SELECT
                (SELECT count(*) FROM Visible WHERE FirstSeenAt >= {todayUtc} AND FirstSeenAt <= {asOf}) AS NewToday,
                (SELECT count(*) FROM Visible WHERE CAST(OverallScore AS REAL) >= 85) AS Priority,
                (SELECT count(*) FROM Visible WHERE ViewedAt IS NULL) AS Unread,
                (SELECT count(*) FROM Tracked WHERE SubmittedAt IS NULL AND CurrentStage='Ready'
                    AND ClosedAt IS NULL AND DiscardedAt IS NULL) AS Ready,
                (SELECT count(*) FROM Tracked WHERE SubmittedAt >= {weekUtc} AND SubmittedAt < {endUtc}
                    AND SubmittedAt <= {asOf}) AS SubmittedThisWeek,
                (SELECT count(*) FROM Tracked WHERE SubmittedAt <= {asOf} AND CurrentStage IN
                    ('Submitted','UnderReview','InitialContact','HrInterview','TechnicalTest','TechnicalInterview',
                     'FinalInterview','OfferReceived')) AS Active,
                (SELECT count(*) FROM Cohort) AS SubmittedInPeriod,
                (SELECT count(*) FROM Cohort WHERE FirstReplyAt <= {asOf}) AS RepliedInPeriod
            """).ToArrayAsync(ct);
        var result = counts.Single();
        return Results.Ok(new
        {
            result.NewToday, result.Priority, result.Unread, result.Ready, result.SubmittedThisWeek, result.Active,
            response = new
            {
                start, end = today, submitted = result.SubmittedInPeriod, replied = result.RepliedInPeriod,
                percent = result.SubmittedInPeriod == 0 ? (decimal?)null :
                    Math.Round(100m * result.RepliedInPeriod / result.SubmittedInPeriod, 1)
            }
        });
    }
}
