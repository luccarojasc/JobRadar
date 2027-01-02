using System.Net.Mail;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using JobRadar.Api.Features.Scoring;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Outlook;

public sealed record RecruitmentMessage(string SenderDomain, DateTime ReceivedAt, Stage Target,
    bool Substantive, string[] Links);

public sealed class RecruitmentUpdates(IDbContextFactory<JobRadarDb> factory, TimeProvider clock)
{
    private static readonly Dictionary<string, (Stage Target, bool Substantive)> Subjects = new()
    {
        ["APPLICATION RECEIVED"] = (Stage.Submitted, false),
        ["CANDIDATURA RECEBIDA"] = (Stage.Submitted, false),
        ["HR INTERVIEW INVITATION"] = (Stage.HrInterview, true),
        ["CONVITE PARA ENTREVISTA COM RH"] = (Stage.HrInterview, true),
        ["TECHNICAL TEST INVITATION"] = (Stage.TechnicalTest, true),
        ["CONVITE PARA TESTE TECNICO"] = (Stage.TechnicalTest, true),
        ["TECHNICAL INTERVIEW INVITATION"] = (Stage.TechnicalInterview, true),
        ["CONVITE PARA ENTREVISTA TECNICA"] = (Stage.TechnicalInterview, true),
        ["FINAL INTERVIEW INVITATION"] = (Stage.FinalInterview, true),
        ["CONVITE PARA ENTREVISTA FINAL"] = (Stage.FinalInterview, true),
        ["INTERVIEW INVITATION"] = (Stage.InitialContact, true),
        ["CONVITE PARA ENTREVISTA"] = (Stage.InitialContact, true),
        ["APPLICATION REJECTED"] = (Stage.Rejected, false),
        ["CANDIDATURA REJEITADA"] = (Stage.Rejected, false)
    };

    private static (Stage Target, bool Substantive)? Event(string subject)
    {
        var prefix = subject.Split([" - ", " – ", ":"], 2, StringSplitOptions.None)[0];
        return Subjects.TryGetValue(Ranking.Key(prefix), out var value) ? value : null;
    }

    public static bool Candidate(string subject) => Event(subject) != null;

    public static RecruitmentMessage? Parse(string subject, string? from, string? sender,
        DateTimeOffset? received, string type, string body)
    {
        if (Event(subject) is not { } change || received == null || !MailAddress.TryCreate(from, out var address) ||
            address.Address != from || !string.Equals(from, sender, StringComparison.OrdinalIgnoreCase) ||
            body.Length > 120000) return null;
        IEnumerable<string> links;
        string text;
        if (type.Equals("html", StringComparison.OrdinalIgnoreCase))
        {
            var document = new HtmlDocument { OptionMaxNestedChildNodes = 100 };
            try { document.LoadHtml(body); }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or ApplicationException)
            { return null; }
            links = document.DocumentNode.Descendants("a").Select(a => HtmlEntity.DeEntitize(a.GetAttributeValue("href", "")));
            text = HtmlEntity.DeEntitize(document.DocumentNode.InnerText);
        }
        else if (type.Equals("text", StringComparison.OrdinalIgnoreCase))
        {
            links = Regex.Matches(body, @"https://[^\s<>""']+", RegexOptions.NonBacktracking)
                .Select(m => m.Value.TrimEnd('.', ',', ')'));
            text = body;
        }
        else return null;
        var urls = links.Select(SafeUrl).OfType<string>().Distinct().Take(33).ToArray();
        if (urls.Length is 0 or > 32) return null;
        var evidence = Ranking.Key(text);
        // An explicit interview subject and a corroborating message are both required.
        if (change.Substantive && !Ranking.Contains(evidence, "invite") &&
            !Ranking.Contains(evidence, "convidamos") && !Ranking.Contains(evidence, "convite")) return null;
        var reviewed = change.Target == Stage.Rejected &&
            (evidence.Contains("AFTER REVIEWING YOUR APPLICATION", StringComparison.Ordinal) ||
             evidence.Contains("APOS ANALISAR SUA CANDIDATURA", StringComparison.Ordinal));
        return new(address.Host.ToLowerInvariant(), received.Value.UtcDateTime, change.Target,
            change.Substantive || reviewed, urls);
    }

    private static string? SafeUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == "https" && uri.IsDefaultPort &&
        uri.UserInfo == "" && uri.HostNameType == UriHostNameType.Dns && uri.AbsolutePath.Length > 1
        ? uri.GetLeftPart(UriPartial.Query) : null;

    private static bool Trusted(string sender, string? companyDomain, string link)
    {
        if (!string.IsNullOrWhiteSpace(companyDomain) &&
            sender.Equals(companyDomain.Trim(), StringComparison.OrdinalIgnoreCase)) return true;
        return (sender, new Uri(link).Host) switch
        {
            ("greenhouse.io" or "us.greenhouse-mail.io" or "eu.greenhouse-mail.io",
                "job-boards.greenhouse.io" or "boards.greenhouse.io") => true,
            ("lever.co", "jobs.lever.co") => true,
            ("ashbyhq.com", "jobs.ashbyhq.com") => true,
            _ => false
        };
    }

    public async Task<int> Apply(IEnumerable<RecruitmentMessage> messages, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var changed = 0;
        foreach (var message in messages.OrderBy(m => m.ReceivedAt))
        {
            if (message.ReceivedAt > clock.GetUtcNow().UtcDateTime) continue;
            var matches = await (from candidate in db.Applications
                                 join job in db.Jobs on candidate.JobId equals job.Id
                                 join company in db.Companies on job.CompanyId equals company.Id
                                 where job.ApplyUrl != null && message.Links.Contains(job.ApplyUrl) ||
                                     db.Listings.Any(l => l.JobId == job.Id && l.OriginalUrl != null && message.Links.Contains(l.OriginalUrl))
                                 select new { Application = candidate, company.Domain, job.DiscardedAt, job.ApplyUrl }).Take(2).ToArrayAsync(ct);
            if (matches.Length != 1 || matches[0].DiscardedAt != null) continue;
            var match = matches[0];
            var stored = await db.Listings.Where(l => l.JobId == match.Application.JobId && l.OriginalUrl != null &&
                message.Links.Contains(l.OriginalUrl)).Select(l => l.OriginalUrl!).Distinct().ToArrayAsync(ct);
            if (!stored.Append(match.ApplyUrl).OfType<string>().Any(link => message.Links.Contains(link) &&
                Trusted(message.SenderDomain, match.Domain, link))) continue;

            var app = matches[0].Application;
            var latest = await db.StageChanges.Where(s => s.JobId == app.JobId)
                .OrderByDescending(s => s.Id).FirstOrDefaultAsync(ct);
            if (latest == null || message.ReceivedAt <= latest.AtUtc) continue;
            if (message.Target == Stage.Submitted)
            {
                if (app.SubmittedAt != null || latest.Stage > Stage.Ready) continue;
                app.SubmittedAt = message.ReceivedAt;
            }
            else
            {
                if (app.SubmittedAt == null || message.ReceivedAt <= app.SubmittedAt ||
                    latest.Stage >= Stage.Hired || message.Target <= latest.Stage) continue;
                if (message.Substantive && app.FirstReplyAt == null) app.FirstReplyAt = message.ReceivedAt;
            }
            db.StageChanges.Add(new StageChange { JobId = app.JobId, Stage = message.Target, AtUtc = message.ReceivedAt });
            await db.SaveChangesAsync(ct);
            changed++;
        }
        await tx.CommitAsync(ct);
        return changed;
    }
}
