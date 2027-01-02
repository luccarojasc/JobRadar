using System.Diagnostics;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace JobRadar.Desktop;

internal sealed class MainWindow : Form
{
    private readonly WebView2 view = new() { Dock = DockStyle.Fill, AllowExternalDrop = false };
    private readonly Uri origin;
    private readonly bool smoke;
    private readonly bool restart;
    private readonly string directory;
    public int ExitCode { get; private set; } = 1;

    public MainWindow(Uri origin, string directory, bool smoke, bool restart)
    {
        this.origin = origin;
        this.smoke = smoke;
        this.restart = restart;
        this.directory = directory;
        Text = "JobRadar";
        ClientSize = new Size(1100, 720);
        StartPosition = FormStartPosition.CenterScreen;
        Controls.Add(view);
        Shown += InitializeAsync;
    }

    private async void InitializeAsync(object? sender, EventArgs args)
    {
        try
        {
            var profile = Path.Combine(directory, "WebView2");
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: profile);
            if (IsDisposed) return;
            await view.EnsureCoreWebView2Async(environment);
            if (IsDisposed) return;
            var core = view.CoreWebView2;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsWebMessageEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            core.DownloadStarting += (_, e) =>
            {
                var expected = "blob:" + origin.GetLeftPart(UriPartial.Authority) + "/";
                var filename = Path.GetFileName(e.ResultFilePath);
                var mime = e.DownloadOperation.MimeType.Split(';', 2)[0].Trim();
                var allowed = (mime == "application/pdf" && filename == "curriculo.pdf") ||
                    (mime == "text/csv" && filename is "vagas.csv" or "candidaturas.csv") ||
                    (mime == "application/json" && filename == "jobradar-dados.json");
                e.Cancel = !e.DownloadOperation.Uri.StartsWith(expected, StringComparison.Ordinal) || !allowed;
            };
            core.FrameNavigationStarting += (_, e) => e.Cancel = true;
            core.NavigationStarting += (_, e) =>
            {
                var destination = Navigation.Decide(origin, e.Uri, e.IsUserInitiated && !e.IsRedirected);
                e.Cancel = destination != Destination.Local;
                if (destination == Destination.Browser) OpenBrowser(e.Uri);
            };
            core.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                if (Navigation.Decide(origin, e.Uri, e.IsUserInitiated) == Destination.Browser)
                    OpenBrowser(e.Uri);
            };
            core.Navigate(origin.AbsoluteUri);
            if (!smoke)
            {
                ExitCode = 0;
                return;
            }

            var changed = false;
            for (var attempt = 0; attempt < 100; attempt++)
            {
                await Task.Delay(200);
                if (IsDisposed) return;
                var ready = await core.ExecuteScriptAsync("""
                    document.querySelector('footer [role=status]')?.textContent === 'Conectado à API local.'
                      && !!document.querySelector('button.theme:enabled')
                    """);
                if (ready != "true") continue;

                var theme = await core.ExecuteScriptAsync("document.documentElement.dataset.theme");
                if (!restart && !changed)
                {
                    if (theme != "\"light\"") break;
                    await core.ExecuteScriptAsync("document.querySelector('button.theme').click()");
                    changed = true;
                    continue;
                }

                if (theme == "\"dark\"" && await core.ExecuteScriptAsync(
                    "document.querySelector('[role=alert]') === null") == "true")
                    ExitCode = 0;
                break;
            }
            Close();
        }
        catch (Exception)
        {
            if (IsDisposed) return;
            if (!smoke) MessageBox.Show(this, "Falha ao carregar a janela. Verifique o WebView2 Runtime.", Text);
            Close();
        }
    }

    private void OpenBrowser(string target)
    {
        if (smoke) return;
        try
        {
            Process.Start(new ProcessStartInfo(new Uri(target).AbsoluteUri) { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(this, "Não foi possível abrir o navegador padrão.", Text);
        }
    }
}
