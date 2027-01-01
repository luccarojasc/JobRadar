using Microsoft.Web.WebView2.Core;

namespace JobRadar.Desktop;

internal static class DesktopHost
{
    [STAThread]
    public static int Main(string[] args)
    {
        var smoke = args is ["--smoke-test"];
        ApplicationConfiguration.Initialize();
        try
        {
            if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "ui", "index.html")))
                return Fail("Compile a interface web antes de iniciar o JobRadar.", smoke);

            CoreWebView2Environment.GetAvailableBrowserVersionString();
            var host = Program.CreateApp([]);
            try
            {
                Program.MigrateAsync(host).GetAwaiter().GetResult();
                host.StartAsync().GetAwaiter().GetResult();
                using var window = new MainWindow(new Uri(host.Urls.Single()), smoke);
                Application.Run(window);
                return window.ExitCode;
            }
            finally
            {
                Task.Run(async () =>
                {
                    try { await host.StopAsync(); }
                    finally { await host.DisposeAsync(); }
                }).GetAwaiter().GetResult();
            }
        }
        catch (WebView2RuntimeNotFoundException)
        {
            return Fail("Instale o Microsoft Edge WebView2 Runtime e abra o JobRadar novamente.", smoke);
        }
        catch (Exception)
        {
            return Fail("Não foi possível iniciar o JobRadar. Feche o aplicativo e tente novamente.", smoke);
        }
    }

    private static int Fail(string message, bool smoke)
    {
        if (!smoke) MessageBox.Show(message, "JobRadar", MessageBoxButtons.OK, MessageBoxIcon.Error);
        return 1;
    }
}
