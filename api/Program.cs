using JobRadar.Api.Features.Status;
using System.Net;

await Program.CreateApp(args).RunAsync();

public partial class Program
{
    public static WebApplication CreateApp(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.WebHost.ConfigureKestrel(server => server.Listen(IPAddress.Loopback, 0));

        var app = builder.Build();
        app.MapStatus();
        return app;
    }
}
