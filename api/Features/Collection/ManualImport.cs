using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using JobRadar.Api.Features.Scoring;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Collection;

public sealed record ManualInput(string? Url, string? Description, string? Title, string? Company);

public sealed class ManualImport(HttpClient http, IDbContextFactory<JobRadarDb> factory, TimeProvider clock)
{
    private const string SourceKey = "Manual";
    private sealed record Target(Board Board, string Id, string Link);

    // Only the parsed board and posting identifiers enter fixed public API routes.
    private static Target? Parse(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            !uri.IsDefaultPort || uri.UserInfo != "") return null;
        var parts = uri.AbsolutePath.TrimEnd('/').Split('/');
        if (parts.Length < 3 || !Regex.IsMatch(parts[1], @"\A[a-zA-Z0-9_-]{1,100}\z")) return null;
        var board = parts[1];
        if (uri.Host is "boards.greenhouse.io" or "job-boards.greenhouse.io" &&
            parts is ["", _, "jobs", var number] && long.TryParse(number, out var n) && n > 0 && n.ToString() == number)
            return new(new(Provider.Greenhouse, board), number, $"https://job-boards.greenhouse.io/{board}/jobs/{number}");
        if (parts.Length != 3 || !Guid.TryParseExact(parts[2], "D", out var guid) || guid == Guid.Empty) return null;
        var id = guid.ToString("D");
        return uri.Host switch
        {
            "jobs.lever.co" => new(new(Provider.Lever, board), id, $"https://jobs.lever.co/{board}/{id}"),
            "jobs.ashbyhq.com" => new(new(Provider.Ashby, board), id, $"https://jobs.ashbyhq.com/{board}/{id}"),
            _ => null
        };
    }

    private async Task<BoardPosting?> Fetch(Target target, CancellationToken ct)
    {
        var (board, id, link) = target;
        var name = board.Identifier;
        if (board.Provider == Provider.Greenhouse)
        {
            var row = await http.GetFromJsonAsync<GreenhouseCollector.Posting>(
                $"https://boards-api.greenhouse.io/v1/boards/{name}/jobs/{id}", ct);
            if (row == null || row.Id.ToString() != id || string.IsNullOrWhiteSpace(row.Title)) return null;
            return new(row.Title.Trim(), link, row.CompanyName, row.Location?.Name,
                GreenhouseCollector.PlainText(row.Content), row.Published?.UtcDateTime);
        }
        if (board.Provider == Provider.Lever)
        {
            var row = await http.GetFromJsonAsync<LeverCollector.Posting>(
                $"https://api.lever.co/v0/postings/{name}/{id}?mode=json", ct);
            if (row == null || row.Id.ToString() != id || string.IsNullOrWhiteSpace(row.Text)) return null;
            var text = string.Join("\n\n", new[] { row.DescriptionPlain, row.AdditionalPlain }
                .Where(s => !string.IsNullOrWhiteSpace(s)));
            return new(row.Text.Trim(), link, null, row.Categories?.Location, text,
                row.CreatedAt is long ms ? DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime : null,
                row.Categories?.Commitment, row.WorkplaceType);
        }
        var snapshot = await http.GetFromJsonAsync<AshbyCollector.Snapshot>(
            $"https://api.ashbyhq.com/posting-api/job-board/{name}", ct);
        var job = snapshot?.Jobs?.FirstOrDefault(j => j?.Id.ToString() == id);
        if (job?.IsListed != true || string.IsNullOrWhiteSpace(job.Title) ||
            !Uri.TryCreate(job.JobUrl, UriKind.Absolute, out var url) || url.GetLeftPart(UriPartial.Path) != link) return null;
        return new(job.Title.Trim(), link, null, job.Location, job.DescriptionPlain, job.PublishedAt?.UtcDateTime,
            job.EmploymentType, job.WorkplaceType ?? (job.IsRemote == true ? "Remote" : null));
    }

    public async Task<IResult> Run(ManualInput input, CancellationToken ct)
    {
        if (input.Url?.Length > 2048 || input.Description?.Length > 50000 ||
            input.Title?.Length > 200 || input.Company?.Length > 200) return Results.BadRequest();
        var text = input.Description?.ReplaceLineEndings("\n").Trim();
        var target = Parse(input.Url?.Trim() ?? "");
        if (target == null && !string.IsNullOrWhiteSpace(input.Url)) return Results.BadRequest();
        BoardPosting? posting = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            if (target == null) return Results.BadRequest();
            try { posting = await Fetch(target, ct); }
            catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException
                or ArgumentException or NotSupportedException) { return Results.UnprocessableEntity(); }
            if (posting == null) return Results.UnprocessableEntity();
            text = posting.Description;
        }
        var title = string.IsNullOrWhiteSpace(input.Title) ? posting?.Title ?? text!.Split('\n')[0] : input.Title.Trim();
        if (title.Length > 200) title = title[..200];
        var name = !string.IsNullOrWhiteSpace(input.Company) ? input.Company.Trim() :
            !string.IsNullOrWhiteSpace(posting?.CompanyName) ? posting.CompanyName :
            target?.Board.Identifier ?? "Empresa não informada";
        var key = target?.Link ?? Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new { title, name, text }))));
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var boardKey = target?.Board.Key;
        var externalId = target?.Id;
        var link = target?.Link;
        var exists = await (from l in db.Listings join s in db.Sources on l.SourceId equals s.Id
                            where (s.SourceKey == SourceKey && l.ExternalKey == key) ||
                                (link != null && (l.OriginalUrl == link || (s.SourceKey == boardKey && l.ExternalKey == externalId)))
                            select l.Id).AnyAsync(ct);
        if (exists) return Results.Conflict();
        var source = await db.Sources.SingleOrDefaultAsync(s => s.SourceKey == SourceKey, ct);
        if (source == null)
        {
            source = new Source { SourceKey = SourceKey, Kind = SourceKey, Enabled = false };
            db.Sources.Add(source);
        }
        var company = await db.Companies.FirstOrDefaultAsync(c => c.Name == name, ct);
        if (company == null)
        {
            company = new Company { Name = name };
            db.Companies.Add(company);
        }
        await db.SaveChangesAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var job = new Job { CompanyId = company.Id, Title = title, Description = text, ApplyUrl = link,
            Location = posting?.Location, WorkMode = posting?.WorkMode, Contract = posting?.Contract, FirstSeenAt = now };
        var profile = await ScoreCache.Current(db);
        if (profile != null) ScoreCache.Apply(job, profile, now);
        db.Jobs.Add(job);
        await db.SaveChangesAsync(ct);
        db.Listings.Add(new Listing { JobId = job.Id, SourceId = source.Id, ExternalKey = key,
            OriginalUrl = link, FirstSeenAt = now, LastSeenAt = now, PublishedAt = posting?.Published });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.Ok(new { job.Id, job.Title });
    }
}
