using JobRadar.Api.Features.Outlook;
using JobRadar.Api.Persistence;
using JobRadar.Api.Features.Scoring;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Collection;

public sealed class CollectionCycle(BoardScheduler boards, CollectionPlan plan, LoadMonitor load,
    OutlookSession outlook, TimeProvider clock, IDbContextFactory<JobRadarDb> factory)
{
    private readonly SemaphoreSlim gate = new(1, 1);
    public bool RankingPending { get; set; }
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<IResult> Run(string? key, CancellationToken ct)
    {
        if (key is not (null or "all") && !CollectionPlan.Defaults.ContainsKey(key)) return Results.BadRequest();
        if (!await gate.WaitAsync(0, ct)) return Results.Conflict();
        try
        {
            if (load.High()) return Results.Ok(new { code = "load" });
            if (RankingPending)
            {
                await using var db = await factory.CreateDbContextAsync(ct);
                await ScoreCache.OnStartup(db);
                RankingPending = false;
            }
            var attempts = key != null && CollectionPlan.IsMail(key) ? 0 : await boards.RunDueAsync(ct, key);
            if ((key is null or "Alerts" or "all") && plan["Alerts"].Enabled && outlook.Ready && !load.High())
            {
                var mail = plan.Mail;
                var interval = key == null ? plan["Alerts"].Minutes : 15;
                if ((mail.Retry == null || mail.Retry <= Now) && (mail.Attempt == null || mail.Attempt <= Now.AddMinutes(-interval)))
                {
                    await outlook.Run("alerts", null, ct);
                    attempts++;
                }
            }
            if ((key is null or "all" or "Recruitment") && plan["Recruitment"].Enabled && outlook.Ready && !load.High() &&
                !(plan.Mail.Retry > Now) && !(plan.Recruitment.Attempt > Now.AddMinutes(-plan["Recruitment"].Minutes)))
            {
                await outlook.Run("recruitment", null, ct);
                attempts++;
            }
            if (key == null && outlook.ReportsEnabled && outlook.Ready && !load.High() && !(plan.Mail.Retry > Now))
                await outlook.Run("reports", null, ct);
            return Results.Ok(new { code = attempts > 0 ? "attempted" : "waiting", attempts });
        }
        finally { gate.Release(); }
    }

    public async Task<object> Status(JobRadarDb db, CancellationToken ct)
    {
        var sources = await db.Sources.AsNoTracking().ToListAsync(ct);
        var areas = await db.Preferences.AnyAsync(p => p.AreaWeightsJson != "{}", ct);
        var mail = plan.Mail;
        var rows = CollectionPlan.Defaults.Keys.Select(key =>
        {
            var group = sources.Where(s => CollectionPlan.Group(s) == key && s.Enabled).ToArray();
            var alerts = CollectionPlan.IsMail(key);
            var timing = key == "Recruitment" ? plan.Recruitment : mail;
            var rule = plan[key];
            return new
            {
                key, rule.Enabled, rule.Minutes, locked = plan.Locked(key),
                ready = alerts ? outlook.Ready : areas,
                last = alerts ? timing.Success : group.Max(s => s.LastSuccessAt),
                failures = alerts ? (mail.Retry.HasValue ? 1 : 0) : group.Count(s => s.LastErrorCode != null),
                pending = alerts ? 0 : group.Count(s => s.NextRunAt <= Now)
            };
        }).ToArray();
        return new { high = load.High(), rows,
            remotive = sources.FirstOrDefault(s => s.SourceKey == Aggregators.Remotive.Key)?.LastSuccessAt };
    }
}
