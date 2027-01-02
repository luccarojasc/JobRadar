using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Collection;

internal static class Discovery
{
    // Aliases are curated from public company feeds. Alert values never become URLs.
    private static readonly Dictionary<string, Board> Leads = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Brex"] = new(Provider.Greenhouse, "brex"),
        ["Wildlife Studios"] = new(Provider.Greenhouse, "wildlifestudios"),
        ["Cloudflare"] = new(Provider.Greenhouse, "cloudflare")
    };

    public static async Task<IEnumerable<Board>> FromAlerts(JobRadarDb db,
        IReadOnlyDictionary<string, Source> sources, CancellationToken ct)
    {
        var boards = new HashSet<Board>();
        foreach (var board in Leads.Values)
        {
            // Keep validated boards and pending retries even if the alert disappears.
            if (sources.ContainsKey(board.Key)) boards.Add(board);
        }
        if (boards.Count == Leads.Count || !sources.Values.Any(s => s.Kind == "MailAlert")) return boards;
        var aliases = Leads.Keys.Select(name => name.ToUpperInvariant()).ToArray();
        var names = await (from listing in db.Listings
                           join source in db.Sources on listing.SourceId equals source.Id
                           join job in db.Jobs on listing.JobId equals job.Id
                           join company in db.Companies on job.CompanyId equals company.Id
                           where source.Kind == "MailAlert" && listing.ClosedAt == null &&
                               job.ClosedAt == null && job.DiscardedAt == null &&
                               aliases.Contains(company.Name.Trim().ToUpper())
                           select company.Name).Distinct().ToListAsync(ct);
        foreach (var name in names)
            if (Leads.TryGetValue(name.Trim(), out var board)) boards.Add(board);
        return boards;
    }
}
