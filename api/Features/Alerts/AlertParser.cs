using System.Net;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using Microsoft.AspNetCore.WebUtilities;

namespace JobRadar.Api.Features.Alerts;

public enum AlertSource { LinkedIn, Gupy, Indeed }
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
        return null;
    }

    public static AlertSource? Identify(string? from, string? sender, string? subject)
    {
        if (subject is not { Length: > 0 and <= 500 } ||
            !Regex.IsMatch(subject, @"\b(vagas?|jobs?|opportunities|oportunidades?|recomendaç[ãõ]o|recomendações|recommended|alertas?)\b",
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
