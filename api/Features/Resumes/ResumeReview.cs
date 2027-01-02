using System.Text;
using System.Text.RegularExpressions;
using JobRadar.Api.Features.Scoring;

namespace JobRadar.Api.Features.Resumes;

public static class ResumeReview
{
    public record Change(string Section, int[] Order, int[] Omitted, string[] Keywords);
    public record Preview(string Latex, List<Change> Changes);
    private record Item(int Number, string Text, string[] Matches);

    // Only standalone list labels can be omitted. Preserve numbers, nested commands and prose.
    private static readonly Regex Skill = new(
        @"\A\\item[ \t]+[\p{L}+#. /-]{1,80}\z", RegexOptions.NonBacktracking);
    private static readonly Regex Terms = new(
        @"[\p{L}][\p{L}\p{N}+#]*(?:\.[\p{L}\p{N}]+)*", RegexOptions.NonBacktracking);
    private static readonly HashSet<string> Ignore = new(
        "ITEM TEXTBF TEXTIT BEGIN END PARA COM UMA DOS DAS QUE THE AND FOR WITH FROM THIS".Split(' '));

    private static string Canonical(string term) => term switch
    {
        "POSTGRES" => "POSTGRESQL",
        "JS" => "JAVASCRIPT",
        "NODEJS" => "NODE.JS",
        _ => term
    };

    private static IEnumerable<string> Words(string text) =>
        Terms.Matches(Ranking.Key(text)).Select(m => m.Value)
            .Where(t => (t.Length >= 3 || t is "JS" or "C#" or "GO" or "BI") && !Ignore.Contains(t)).Distinct();

    // Expand only known, standalone skill labels. Never insert raw text from the posting.
    private static string ExpandLabel(string text, HashSet<string> advertised)
    {
        var label = text.Trim();
        var replacement = label switch
        {
            @"\item JS" when advertised.Contains("JAVASCRIPT") => @"\item JavaScript",
            @"\item Postgres" when advertised.Contains("POSTGRESQL") => @"\item PostgreSQL",
            @"\item NodeJS" when advertised.Contains("NODE.JS") => @"\item Node.js",
            _ => null
        };
        return replacement == null ? text : text.Replace(label, replacement, StringComparison.Ordinal);
    }

    public static Preview? Build(string latex, string ad, bool focusSkills)
    {
        var advertised = Words(ad).ToHashSet();
        var terms = advertised.Select(Canonical).ToHashSet();
        var output = new StringBuilder();
        var changes = new List<Change>();
        var items = new List<Item>();
        var buffer = new StringBuilder();
        string? section = null;
        string separator = "";

        // Keep original line endings, delimiters and every unmarked character.
        foreach (Match line in Regex.Matches(latex, @"[^\r\n]*(?:\r\n|\r|\n|\z)"))
        {
            var marker = line.Value.Trim();
            if (!marker.StartsWith("% JR:", StringComparison.Ordinal))
            {
                (section == null ? output : buffer).Append(line.Value);
                continue;
            }
            if (section == null)
            {
                section = marker[5..];
                if (section is not ("summary" or "skills" or "experience" or "keywords")) return null;
                output.Append(line.Value);
                continue;
            }
            if (marker is not ("% JR:next" or "% JR:end")) return null;
            var text = buffer.ToString();
            buffer.Clear();
            if (string.IsNullOrWhiteSpace(text)) return null;
            if (section is "skills" or "keywords") text = ExpandLabel(text, advertised);
            var matches = Words(text).Where(t => terms.Contains(Canonical(t))).ToArray();
            items.Add(new(items.Count + 1, text, matches));
            if (marker == "% JR:next")
            {
                if (separator.Length > 0 && separator != line.Value) return null;
                separator = line.Value;
                continue;
            }

            var ranked = items.OrderByDescending(i => i.Matches.Length).ToArray();
            var filter = focusSkills && section == "skills" && ranked[0].Matches.Length > 0;
            var kept = ranked.Where(i => !filter || i.Matches.Length > 0 || !Skill.IsMatch(i.Text.Trim())).ToArray();
            output.AppendJoin(separator, kept.Select(i => i.Text)).Append(line.Value);
            changes.Add(new(section, kept.Select(i => i.Number).ToArray(),
                ranked.Except(kept).Select(i => i.Number).ToArray(),
                kept.SelectMany(i => i.Matches).Distinct().Take(12).ToArray()));
            section = null;
            separator = "";
            items.Clear();
        }
        return section == null ? new(output.ToString(), changes) : null;
    }
}
