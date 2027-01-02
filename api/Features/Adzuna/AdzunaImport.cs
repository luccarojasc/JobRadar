using JobRadar.Api.Features.Aggregators;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Adzuna;

// Not registered in production until the account terms and attribution are verified.
public sealed class AdzunaImport(IDbContextFactory<JobRadarDb> factory, AdzunaClient client,
    AdzunaOptions options, TimeProvider clock)
{
    public const string SourceKey = "Adzuna:br";

    public Task<string> Run(CancellationToken ct) => options.Status == "ready"
        ? new SearchImport(factory, clock, SourceKey, "Adzuna", options.Interval, client.Search).Run(ct)
        : Task.FromResult(options.Status);
}
