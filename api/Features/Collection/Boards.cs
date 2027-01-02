namespace JobRadar.Api.Features.Collection;

public enum Provider { Greenhouse, Lever, Ashby }

public sealed record Board(Provider Provider, string Identifier)
{
    public bool IsCareerPage => Provider == Provider.Greenhouse && Identifier is "stripe" or "brex";

    public string? CareerUrl(string id) => !IsCareerPage ? null : Identifier switch
    {
        "stripe" => $"https://stripe.com/jobs/search?gh_jid={id}",
        "brex" => $"https://www.brex.com/careers/{id}?gh_jid={id}",
        _ => null
    };

    public string Key => $"{Provider}:{Identifier}";
}

public sealed record BoardCatalog(IReadOnlyList<Board> Boards, bool RequireAreas = false)
{
    // Discovery only. See docs/boards.md for public posting references.
    public static BoardCatalog Seeds { get; } = new([
        new(Provider.Greenhouse, "abinbev"),
        new(Provider.Lever, "ciandt"),
        new(Provider.Ashby, "belvo"),
        new(Provider.Greenhouse, "arcoeducacao"),
        new(Provider.Lever, "voxy"),
        new(Provider.Ashby, "latitud"),
        new(Provider.Greenhouse, "stone"),
        new(Provider.Greenhouse, "gympass"),
        new(Provider.Greenhouse, "stripe")
    ], RequireAreas: true);
}

public enum RunStatus { Complete, Partial, Failed, RateLimited, BoardNotFound }

public sealed record CollectionResult(RunStatus Status, bool HasEligibleOpening = false,
    string? Cursor = null, TimeSpan? RetryAfter = null);

public interface IBoardCollector
{
    Provider Provider { get; }

    // Complete means every page of this exact board was processed and committed.
    // Replaying the same cursor must be safe after an interrupted run.
    Task<CollectionResult> CollectAsync(Board board, string? cursor, CancellationToken cancellation);
}
