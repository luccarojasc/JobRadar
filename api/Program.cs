using JobRadar.Api.Features.Transfer;
using JobRadar.Api.Features.Dashboard;
using JobRadar.Api.Features.Applications;
using JobRadar.Api.Features.Resumes;
using JobRadar.Api.Features.Aggregators;
using JobRadar.Api.Features.Alerts;
using JobRadar.Api.Features.Outlook;
using JobRadar.Api.Features.Feed;
using JobRadar.Api.Features.Scoring;
using JobRadar.Api.Features.Profiles;
using JobRadar.Api.Features.Collection;
using JobRadar.Api.Features.Appearance;
using Microsoft.Extensions.FileProviders;
using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;
using JobRadar.Api.Features.Status;
using System.Net;

await using var host = Program.CreateApp(args);
await Program.MigrateAsync(host);
await host.RunAsync();

public partial class Program
{
    public static async Task MigrateAsync(WebApplication host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<JobRadarDb>();
        await db.Database.MigrateAsync();
        if (scope.ServiceProvider.GetService<DiscardQueue>() is { } queue) await queue.Restore(db);
        if (host.Services.GetService<LoadMonitor>()?.High() == true)
            host.Services.GetRequiredService<CollectionCycle>().RankingPending = true;
        else await ScoreCache.OnStartup(db);
    }

    public static string DataDirectory()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.Create);
        if (!Path.IsPathFullyQualified(root))
            throw new InvalidOperationException("Local application data directory unavailable.");
        return Directory.CreateDirectory(Path.Combine(root, "JobRadar")).FullName;
    }

    public static WebApplication CreateApp(string[] args, string? uiDirectory = null,
        string? dataDirectory = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddScoped<JobStore>();
        builder.Services.AddHttpClient<ManualImport>(http =>
        {
            http.Timeout = TimeSpan.FromSeconds(20);
            http.MaxResponseContentBufferSize = 8 * 1024 * 1024;
        }).RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AllowAutoRedirect = false, UseCookies = false
        });
        builder.Services.AddHttpClient<Remotive>(http =>
        {
            http.Timeout = TimeSpan.FromSeconds(30);
            http.MaxResponseContentBufferSize = 8 * 1024 * 1024;
        }).RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AllowAutoRedirect = false, UseCookies = false
        });
        builder.Services.AddHttpClient<InboxReader>(http =>
        {
            http.Timeout = TimeSpan.FromSeconds(30);
            http.MaxResponseContentBufferSize = 4 * 1024 * 1024;
        }).RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AllowAutoRedirect = false, UseCookies = false
        });
        builder.Services.AddSingleton(new CollectionPlan(dataDirectory ?? DataDirectory(), builder.Configuration));
        builder.Services.AddSingleton<LoadMonitor>();
        builder.Services.AddSingleton<CollectionCycle>();
        builder.Services.AddHttpClient<ReportDelivery>(http => http.Timeout = TimeSpan.FromSeconds(30))
            .RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
            {
                AllowAutoRedirect = false, UseCookies = false
            });
        builder.Services.AddSingleton<AlertStore>();
        builder.Services.AddSingleton<RecruitmentUpdates>();
        builder.Services.AddSingleton(sp => new OutlookSession(dataDirectory ?? DataDirectory(),
            builder.Configuration["Outlook:ClientId"], sp.GetRequiredService<InboxReader>(), sp.GetRequiredService<AlertStore>(),
            sp.GetRequiredService<RecruitmentUpdates>(), sp.GetRequiredService<ReportDelivery>(), sp.GetRequiredService<CollectionPlan>(), sp.GetRequiredService<TimeProvider>()));
        builder.Services.AddSingleton<DiscardQueue>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<DiscardQueue>());
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(BoardCatalog.Seeds);
        AddCollector<GreenhouseCollector>(Provider.Greenhouse);
        AddCollector<LeverCollector>(Provider.Lever);
        AddCollector<AshbyCollector>(Provider.Ashby);

        void AddCollector<T>(Provider provider) where T : class, IBoardCollector
        {
            if (builder.Configuration.GetValue<bool?>($"Collection:{provider}") == false) return;
            builder.Services.AddHttpClient<IBoardCollector, T>(provider.ToString(), client =>
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd("JobRadar/0.2");
                client.Timeout = TimeSpan.FromSeconds(30);
                client.MaxResponseContentBufferSize = 16 * 1024 * 1024;
            }).RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
            {
                AllowAutoRedirect = false, UseCookies = false
            });
        }
        builder.Services.AddSingleton<BoardScheduler>();
        builder.Services.AddHostedService<CollectionWorker>();
        builder.Services.AddDbContextFactory<JobRadarDb>(options =>
        {
            JobRadarDb.Configure(options, Path.Combine(dataDirectory ?? DataDirectory(), "JobRadar.db"));
        });
        builder.WebHost.ConfigureKestrel(server => server.Listen(IPAddress.Loopback, 0));

        var app = builder.Build();
        app.Use(async (context, next) =>
        {
            var request = context.Request;
            var expected = $"127.0.0.1:{context.Connection.LocalPort}";
            if (request.Host.Value != expected ||
                (request.Headers.TryGetValue("Origin", out var origin) && origin != $"http://{expected}"))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            var headers = context.Response.Headers;
            headers.ContentSecurityPolicy = "default-src 'self'; object-src 'none'; base-uri 'none'; frame-ancestors 'none'";
            headers.XContentTypeOptions = "nosniff";
            headers.CacheControl = "no-store";
            await next(context);
        });

        uiDirectory ??= Path.Combine(AppContext.BaseDirectory, "ui");
        if (Directory.Exists(uiDirectory))
        {
            var files = new PhysicalFileProvider(uiDirectory);
            app.Lifetime.ApplicationStopped.Register(files.Dispose);
            app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
            app.UseStaticFiles(new StaticFileOptions { FileProvider = files });
        }
        app.MapStatus();
        app.MapGet("/api/collection", (CollectionCycle cycle, JobRadarDb db, CancellationToken ct) => cycle.Status(db, ct));
        app.MapPut("/api/collection/{key}", (string key, Rule rule, CollectionPlan plan) =>
            plan.Set(key, rule) ? Results.NoContent() : Results.BadRequest());
        app.MapPost("/api/collection/{key}", (string key, CollectionCycle cycle, CancellationToken ct) => cycle.Run(key, ct));
        app.MapGet("/api/outlook", (OutlookSession session) => session.Status());
        app.MapPost("/api/outlook/{action}", (string action, MailCommand command, OutlookSession session, CancellationToken ct) =>
            action == "reports" ? Task.FromResult(Results.NotFound()) : session.Run(action, command.Address?.Trim(), ct));
        app.MapTheme();
        app.MapScores();
        app.MapFeed();
        app.MapPost("/api/manual", (ManualInput input, ManualImport importer, CancellationToken ct) =>
            importer.Run(input, ct));
        app.MapPost("/api/remotive", async (Remotive source, CancellationToken ct) =>
            new { code = await source.Run(ct) });
        app.MapJobActions();
        app.MapApplicationBoard();
        app.MapDashboard();
        app.MapNotes();
        app.MapLocalData();
        app.MapProfile();
        app.MapAnswers();
        app.MapResumes();
        return app;
    }
}

public sealed record MailCommand(string? Address);
