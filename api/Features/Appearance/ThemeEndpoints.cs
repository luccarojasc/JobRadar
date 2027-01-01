using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.Api.Features.Appearance;

public static class ThemeEndpoints
{
    public sealed record Selection(string Theme);

    public static void MapTheme(this WebApplication app)
    {
        app.MapGet("/api/theme", async (JobRadarDb db) =>
            new Selection(await db.Preferences.Select(p => p.Theme).SingleOrDefaultAsync() ?? "Light"));

        app.MapPut("/api/theme", async Task<IResult> (Selection selection, JobRadarDb db) =>
        {
            if (selection.Theme is not ("Light" or "Dark")) return Results.BadRequest();

            var preferences = await db.Preferences.SingleOrDefaultAsync();
            if (preferences is null)
            {
                preferences = new Preferences
                {
                    Id = 1, Theme = selection.Theme, PageSize = 20, ReportingPeriod = "Last30Days",
                    TimeZoneId = "America/Sao_Paulo", AreaWeightsJson = "{}",
                    SalaryRulesJson = "{}", LocationRulesJson = "{}"
                };
                db.Preferences.Add(preferences);
            }
            preferences.Theme = selection.Theme;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }
}
