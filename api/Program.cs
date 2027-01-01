using JobRadar.Api.Persistence;
using Microsoft.EntityFrameworkCore;
using JobRadar.Api.Features.Status;
using System.Net;

await using var host = Program.CreateApp(args);
await using (var scope = host.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<JobRadarDb>().Database.MigrateAsync();
}
await host.RunAsync();

public partial class Program
{
    public static WebApplication CreateApp(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddScoped<JobStore>();
        builder.Services.AddDbContextFactory<JobRadarDb>(options =>
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolderOption.Create);
            if (!Path.IsPathFullyQualified(root))
                throw new InvalidOperationException("Local application data directory unavailable.");
            var directory = Directory.CreateDirectory(Path.Combine(root, "JobRadar"));
            JobRadarDb.Configure(options, Path.Combine(directory.FullName, "JobRadar.db"));
        });
        builder.WebHost.ConfigureKestrel(server => server.Listen(IPAddress.Loopback, 0));

        var app = builder.Build();
        app.MapStatus();
        return app;
    }
}
