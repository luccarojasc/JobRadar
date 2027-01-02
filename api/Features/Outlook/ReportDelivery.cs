using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Outlook;

public sealed record OutboundReport(string Key, string Marker, string Subject, string Body);
public sealed record ReportPeriod(string Key, DateTimeOffset From, DateTimeOffset Through);

public sealed class ReportDelivery(HttpClient http, IDbContextFactory<JobRadarDb> factory, TimeProvider clock,
    IConfiguration configuration)
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    public bool Enabled => configuration.GetValue<bool>("Outlook:Reports");
    public bool ImportantAlerts => configuration.GetValue<bool>("Outlook:ImportantAlerts");

    public static ReportPeriod Latest(DateTimeOffset now, bool weekly)
    {
        var local = TimeZoneInfo.ConvertTime(now, Zone);
        var due = local.Date.AddHours(weekly ? 18 : 8);
        var length = weekly ? 7 : 1;
        if (weekly) due = due.AddDays(-(int)local.DayOfWeek);
        if (due > local.DateTime) due = due.AddDays(-length);
        return new(weekly ? "report:weekly" : "report:daily",
            new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(due.AddDays(-length), Zone)),
            new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(due, Zone)));
    }

    public async Task<IReadOnlyList<OutboundReport>> Pending(IReadOnlyDictionary<string, string> cursors,
        CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var reports = new List<OutboundReport>();
        await using var db = await factory.CreateDbContextAsync(ct);
        if (Enabled)
        {
            foreach (var weekly in new[] { false, true })
            {
                var period = Latest(now, weekly);
                var marker = period.Through.ToString("O", CultureInfo.InvariantCulture);
                if (cursors.TryGetValue(period.Key, out var previous) &&
                    DateTimeOffset.TryParse(previous, CultureInfo.InvariantCulture, out var handled) &&
                    handled >= period.Through) continue;
                var from = period.From.UtcDateTime;
                var through = period.Through.UtcDateTime;
                var jobs = await db.Jobs.CountAsync(j => j.FirstSeenAt >= from && j.FirstSeenAt < through, ct);
                var sent = db.Applications.Where(a => a.SubmittedAt >= from && a.SubmittedAt < through);
                var submitted = await sent.CountAsync(ct);
                var replied = await sent.CountAsync(a => a.FirstReplyAt < through, ct);
                var title = weekly ? "Resumo semanal" : "Resumo diário";
                var body = $"{title}\n{LocalTime(period.From)} a {LocalTime(period.Through)} (São Paulo)\n\n" +
                    $"Vagas registradas: {jobs}\nCandidaturas enviadas: {submitted}\n" +
                    $"Envios do período com resposta efetiva até o fechamento: {replied}\n\nAbra o JobRadar para ver os detalhes.";
                reports.Add(new(period.Key, marker, title, body));
            }
        }

        if (ImportantAlerts)
        {
            const string key = "report:important";
            int.TryParse(cursors.GetValueOrDefault(key), CultureInfo.InvariantCulture, out var lastSeen);
            var cutoff = now.UtcDateTime.AddDays(-1);
            var events = await (from entry in db.StageChanges.AsNoTracking()
                                join job in db.Jobs on entry.JobId equals job.Id
                                join company in db.Companies on job.CompanyId equals company.Id
                                join application in db.Applications on entry.JobId equals application.JobId
                                where entry.Id > lastSeen && entry.AtUtc > cutoff && entry.AtUtc <= now.UtcDateTime &&
                                    application.SubmittedAt != null && job.DiscardedAt == null &&
                                    (entry.Stage == Stage.InitialContact || entry.Stage == Stage.HrInterview ||
                                     entry.Stage == Stage.TechnicalTest || entry.Stage == Stage.TechnicalInterview ||
                                     entry.Stage == Stage.FinalInterview || entry.Stage == Stage.OfferReceived)
                                orderby entry.Id
                                select new { entry.Id, entry.Stage, job.Title, company.Name }).Take(20).ToArrayAsync(ct);
            if (events.Length > 0)
            {
                var items = events.Select(e => $"- {e.Title} · {e.Name} · {StageName(e.Stage)}");
                reports.Add(new(key, events[^1].Id.ToString(CultureInfo.InvariantCulture),
                    "Atualizações importantes de candidaturas", string.Join("\n", items)));
            }
        }
        return reports;
    }

    private static string LocalTime(DateTimeOffset utc) =>
        TimeZoneInfo.ConvertTime(utc, Zone).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    private static string StageName(Stage stage) => stage switch
    {
        Stage.InitialContact => "Contato inicial",
        Stage.HrInterview => "Entrevista com RH",
        Stage.TechnicalTest => "Teste técnico",
        Stage.TechnicalInterview => "Entrevista técnica",
        Stage.FinalInterview => "Entrevista final",
        Stage.OfferReceived => "Proposta recebida",
        _ => throw new ArgumentOutOfRangeException(nameof(stage))
    };

    public async Task<(HttpStatusCode Status, DateTime? Retry)> Send(string token, string owner, OutboundReport report, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://graph.microsoft.com/v1.0/me/sendMail");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = JsonContent.Create(new
        {
            message = new
            {
                subject = "[JobRadar] " + report.Subject,
                body = new { contentType = "Text", content = report.Body },
                toRecipients = new[] { new { emailAddress = new { address = owner } } },
                internetMessageHeaders = new[] { new { name = "x-jobradar-report", value = "1" } }
            },
            saveToSentItems = true
        });
        using var response = await http.SendAsync(request, ct);
        var retry = response.Headers.RetryAfter;
        return (response.StatusCode, retry?.Date?.UtcDateTime ?? clock.GetUtcNow().UtcDateTime + retry?.Delta);
    }
}
