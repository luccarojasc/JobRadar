using System.Net;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using Microsoft.AspNetCore.WebUtilities;

namespace JobRadar.Api.Features.Alerts;

public enum AlertSource { LinkedIn, Gupy, Indeed, Glassdoor, Vagas, Wellfound }
public record Opening(AlertSource Source, string Key, string Url, string Title, string? Company, string? Location);

public static class AlertParser
{
    private static bool Domain(string host, string domain) =>
        host == domain || host.EndsWith("." + domain, StringComparison.Ordinal);

    private static AlertSource? Provider(string? address)
    {
        if (!System.Net.Mail.MailAddress.TryCreate(address, out var mail) || mail.Address != address) return null;
        var domain = mail.Host.ToLowerInvariant();
        if (Domain(domain, "linkedin.com")) return AlertSource.LinkedIn;
        if (Domain(domain, "gupy.io")) return AlertSource.Gupy;
        if (Domain(domain, "indeed.com") || Domain(domain, "indeedmail.com") ||
            Domain(domain, "indeed.com.br")) return AlertSource.Indeed;
        if (Domain(domain, "glassdoor.com") || Domain(domain, "glassdoor.com.br")) return AlertSource.Glassdoor;
        if (Domain(domain, "vagas.com.br")) return AlertSource.Vagas;
        if (Domain(domain, "wellfound.com")) return AlertSource.Wellfound;
        return null;
    }

    public static AlertSource? Identify(string? from, string? sender, string? subject)
    {
        if (subject is not { Length: > 0 and <= 500 } ||
            !Regex.IsMatch(subject, @"\b(vagas?|jobs?|opportunities|oportunidades?|recomendaç[ãõ]o|recomendações|recommended|alertas?|empregos?|job matches)\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ||
            Regex.IsMatch(subject, @"^\s*(re|fw|fwd|enc):|\b(candidatura|entrevista|application|interview)\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return null;
        var provider = Provider(from);
        return provider == Provider(sender) ? provider : null;
    }

    private static (string Key, string Url)? Link(AlertSource source, string value)
    {
        if (value.Length > 4096 || !Uri.TryCreate(value, UriKind.Absolute, out var url) ||
            url.Scheme != "https" || url.UserInfo != "" || !url.IsDefaultPort) return null;
        var host = url.IdnHost;
        var path = url.AbsolutePath.TrimEnd('/');
        if (source == AlertSource.LinkedIn && host is "www.linkedin.com" or "linkedin.com" or "br.linkedin.com")
        {
            var match = Regex.Match(path, @"^/(?:comm/)?jobs/view/(?:[^/]+-)?([0-9]{1,20})$");
            if (match.Success)
            {
                var id = match.Groups[1].Value;
                return (id, "https://www.linkedin.com/jobs/view/" + id);
            }
        }
        if (source == AlertSource.Gupy && Regex.IsMatch(host, @"^[a-z0-9-]{1,63}\.gupy\.io$") &&
            Regex.IsMatch(path, @"^/jobs/[0-9]{1,20}$"))
            return (host + path, "https://" + host + path);
        if (source == AlertSource.Indeed && host is "indeed.com" or "www.indeed.com" or "br.indeed.com" or "www.indeed.com.br"
            && path is "/viewjob" or "/rc/clk" or "/pagead/clk")
        {
            var query = QueryHelpers.ParseQuery(url.Query);
            var id = query.TryGetValue("jk", out var keys) ? keys.ToString() : null;
            if (id != null && Regex.IsMatch(id, @"\A[0-9a-fA-F]{16}\z"))
                return (id.ToLowerInvariant(), "https://" + host + "/viewjob?jk=" + id.ToLowerInvariant());
        }
        if (source == AlertSource.Glassdoor &&
            host is "glassdoor.com" or "www.glassdoor.com" or "glassdoor.com.br" or "www.glassdoor.com.br")
        {
            var detail = Regex.IsMatch(path, @"^/job-listing/[a-zA-Z0-9_%.-]+\.htm$");
            if (!detail && path is not ("/partner/jobListing.htm" or "/Job/jobListing.htm")) return null;
            var ids = QueryHelpers.ParseQuery(url.Query)
                .Where(pair => pair.Key.Equals("jl", StringComparison.OrdinalIgnoreCase) ||
                    pair.Key.Equals("jobListingId", StringComparison.OrdinalIgnoreCase))
                .SelectMany(pair => pair.Value).ToArray();
            if (ids.Length != 1 || ids[0] is not { } id || !Regex.IsMatch(id, @"\A[0-9]{1,20}\z")) return null;
            return (id, "https://" + host + path + (detail ? "?jl=" : "?jobListingId=") + id);
        }
        if (source == AlertSource.Vagas && host is "vagas.com.br" or "www.vagas.com.br")
        {
            var match = Regex.Match(path, @"^/(?:vagas/)?v([0-9]{1,20})(?:/[a-zA-Z0-9_%.-]+)?$");
            if (match.Success) return (match.Groups[1].Value, "https://www.vagas.com.br" + path);
        }
        if (source == AlertSource.Wellfound && host is "wellfound.com" or "www.wellfound.com")
        {
            var match = Regex.Match(path, @"^/(?:company/[a-zA-Z0-9_-]+/)?jobs/([0-9]{1,20})(?:-[a-zA-Z0-9_%.-]+)?$");
            if (match.Success) return (match.Groups[1].Value, "https://wellfound.com" + path);
        }
        return null;
    }

    private static string? Field(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 250 || text.Contains('@') ||
            text.Contains("://") || text.Contains('<') || text.Contains('>')) return null;
        return Regex.Replace(text, @"\s+", " ").Trim();
    }

    public static IReadOnlyList<Opening> Parse(AlertSource source, string type, string content)
    {
        if (content.Length > 512_000) return [];
        var found = new Dictionary<string, Opening>();
        void Add(string href, string label, string? company = null, string? location = null)
        {
            if (Link(source, href) is not { } link) return;
            var parts = label.Split(" | ", 3);
            var title = Field(parts[0]);
            if (title == null || Regex.IsMatch(title,
                @"^(ver vaga|ver mais|saiba mais|candidatar-se|aplicar|view job|apply( now)?|learn more)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return;
            found.TryAdd(link.Key, new(source, link.Key, link.Url, title,
                Field(company ?? parts.ElementAtOrDefault(1)), Field(location ?? parts.ElementAtOrDefault(2))));
        }

        if (type.Equals("html", StringComparison.OrdinalIgnoreCase))
        {
            var document = new HtmlDocument { OptionMaxNestedChildNodes = 100 };
            try { document.LoadHtml(content); }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or ApplicationException) { return []; }
            foreach (var anchor in document.DocumentNode.Descendants("a").Take(300))
            {
                var card = anchor.Ancestors().Take(5).FirstOrDefault(n =>
                    n.Name is "li" or "article" || n.HasClass("job-card"));
                string? Detail(string name) => WebUtility.HtmlDecode(card?.Descendants()
                    .FirstOrDefault(n => n.HasClass(name))?.InnerText);
                Add(WebUtility.HtmlDecode(anchor.GetAttributeValue("href", "")),
                    WebUtility.HtmlDecode(anchor.InnerText).Trim(), Detail("company"), Detail("location"));
            }
        }
        else if (type.Equals("text", StringComparison.OrdinalIgnoreCase))
        {
            var lines = content.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length && found.Count < 100; i++)
            {
                var start = lines[i].IndexOf("https://", StringComparison.OrdinalIgnoreCase);
                if (start < 0) continue;
                var title = start > 0 ? lines[i][..start].TrimEnd(' ', '-', ':') : i > 0 ? lines[i - 1] : "";
                Add(lines[i][start..], title);
            }
        }
        return found.Values.Take(100).ToArray();
    }
}
