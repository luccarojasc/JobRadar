using JobRadar.Api.Features.Alerts;
using JobRadar.Api.Features.Collection;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Identity.Client;

namespace JobRadar.Api.Features.Outlook;

public sealed record MailState(string ClientId, string Account, string Owner, byte[] Cache,
    Dictionary<string, string> Cursors);

[SupportedOSPlatform("windows")]
public sealed class WindowsVault(string directory)
{
    private readonly string path = Path.Combine(directory, "credentials", "outlook.bin");
    public bool Exists => File.Exists(path);

    public MailState Read()
    {
        var bytes = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
        try { return JsonSerializer.Deserialize<MailState>(bytes) ?? throw new InvalidDataException(); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    public void Write(MailState state)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(state);
        try
        {
            File.WriteAllBytes(path + ".tmp", ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser));
            File.Move(path + ".tmp", path, true);
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    public void Clear()
    {
        File.Delete(path + ".tmp");
        File.Delete(path);
    }
}

public sealed class OutlookSession(string directory, string? clientId, InboxReader reader, AlertStore store, RecruitmentUpdates recruitment, ReportDelivery reports, CollectionPlan plan, TimeProvider clock)
{
    private static readonly string[] Scopes = ["https://graph.microsoft.com/Mail.Read", "https://graph.microsoft.com/Mail.Send"];
    private readonly SemaphoreSlim gate = new(1, 1);
    private const string Checkpoint = "inbox:diagnostic";
    private bool Configured => Guid.TryParse(clientId, out var id) && id != Guid.Empty;

    public bool Ready => OperatingSystem.IsWindows() && Configured && new WindowsVault(directory).Exists;

    public bool ReportsEnabled => reports.Enabled || reports.ImportantAlerts;

    public object Status() => new
    {
        reports = reports.Enabled, importantAlerts = reports.ImportantAlerts,
        automatic = plan["Alerts"].Enabled,
        supported = OperatingSystem.IsWindows(), configured = Configured,
        linked = OperatingSystem.IsWindows() && new WindowsVault(directory).Exists
    };

    public async Task<IResult> Run(string action, string? address, CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows()) return Results.StatusCode(503);
        if (!await gate.WaitAsync(0, ct)) return Results.Conflict();
        try
        {
            var vault = new WindowsVault(directory);
            if (action == "disconnect")
            {
                vault.Clear();
                return Results.NoContent();
            }
            if (!Configured) return Results.StatusCode(503);
            var app = PublicClientApplicationBuilder.Create(clientId)
                .WithAuthority(AzureCloudInstance.AzurePublic, AadAuthorityAudience.PersonalMicrosoftAccount)
                .WithRedirectUri("http://localhost")
                .Build();
            byte[]? cache = null;
            app.UserTokenCache.SetBeforeAccess(args =>
            {
                if (cache != null) args.TokenCache.DeserializeMsalV3(cache);
            });
            app.UserTokenCache.SetAfterAccess(args =>
            {
                if (args.HasStateChanged) cache = args.TokenCache.SerializeMsalV3();
            });
            if (action == "connect")
            {
                if (vault.Exists) return Results.Conflict();
                if (!System.Net.Mail.MailAddress.TryCreate(address, out var parsed) ||
                    parsed.Address != address) return Results.BadRequest();
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromMinutes(5));
                var auth = await app.AcquireTokenInteractive(Scopes).WithUseEmbeddedWebView(false)
                    .WithPrompt(Prompt.SelectAccount).ExecuteAsync(timeout.Token);
                if (!string.Equals(auth.Account.Username, address, StringComparison.OrdinalIgnoreCase))
                    return Results.BadRequest();
                vault.Write(new(clientId!, auth.Account.HomeAccountId.Identifier, address,
                    cache ?? throw new InvalidDataException(), new()));
                return Results.NoContent();
            }
            if (action is not ("check" or "alerts" or "recruitment" or "reports") || !vault.Exists) return Results.Conflict();
            var now = clock.GetUtcNow().UtcDateTime;
            if (plan.Mail.Retry > now) return Results.StatusCode(429);
            if (action == "alerts") plan.Record(plan.Mail with { Attempt = now, Retry = null });
            var state = vault.Read();
            if (state.ClientId != clientId) return Results.Conflict();
            IReadOnlyList<OutboundReport> pending = [];
            if (action == "reports")
            {
                if (!ReportsEnabled) return Results.NoContent();
                pending = await reports.Pending(state.Cursors, ct);
                if (pending.Count == 0) return Results.NoContent();
            }
            cache = state.Cache;
            var account = await app.GetAccountAsync(state.Account);
            if (account == null || !string.Equals(account.Username, state.Owner, StringComparison.OrdinalIgnoreCase))
                return Results.Unauthorized();
            var result = await app.AcquireTokenSilent(Scopes, account).ExecuteAsync(ct);
            if (result.Account.HomeAccountId.Identifier != state.Account) return Results.Unauthorized();
            if (action == "reports")
            {
                foreach (var report in pending)
                {
                    // Reserve durably before sending. An uncertain transport result must not duplicate a report.
                    var prior = state.Cursors.GetValueOrDefault(report.Key);
                    state.Cursors[report.Key] = report.Marker;
                    vault.Write(state with { Cache = cache ?? throw new InvalidDataException() });
                    var (status, retry) = await reports.Send(result.AccessToken, state.Owner, report, ct);
                    if (status == System.Net.HttpStatusCode.Accepted) continue;
                    if (status == System.Net.HttpStatusCode.TooManyRequests)
                    {
                        if (prior == null) state.Cursors.Remove(report.Key);
                        else state.Cursors[report.Key] = prior;
                        vault.Write(state with { Cache = cache });
                        var minimum = now.AddMinutes(30);
                        plan.Record(plan.Mail with { Retry = retry > minimum ? retry : minimum });
                    }
                    return Results.StatusCode(status == System.Net.HttpStatusCode.TooManyRequests ? 429 : 502);
                }
                return Results.NoContent();
            }
            // Replay older Inbox pages once for the expanded set of providers.
            var checkpoint = action switch { "alerts" => "inbox:alerts:v2", "recruitment" => "inbox:recruitment:v1", _ => Checkpoint };
            List<Opening>? alerts = action == "alerts" ? [] : null;
            List<RecruitmentMessage>? updates = action == "recruitment" ? [] : null;
            if (updates != null) plan.RecordRecruitment(plan.Recruitment with { Attempt = now });
            var page = await reader.Check(result.AccessToken, state.Owner, state.Cursors.GetValueOrDefault(checkpoint), ct, alerts, updates);
            var changed = updates is { Count: > 0 } ? await recruitment.Apply(updates, ct) : 0;
            // Commit jobs first. Replaying a page after a cache write failure is safe.
            var added = alerts is { Count: > 0 } ? await store.Import(alerts, ct) : 0;
            state.Cursors[checkpoint] = page.Cursor;
            vault.Write(state with { Cache = cache ?? throw new InvalidDataException() });
            if (action == "alerts") plan.Record(new(now, clock.GetUtcNow().UtcDateTime));
            if (action == "recruitment") plan.RecordRecruitment(new(now, clock.GetUtcNow().UtcDateTime));
            return Results.Ok(new { page.Accepted, page.Ignored, page.More, added, changed });
        }
        catch (MsalUiRequiredException) { return Results.Unauthorized(); }
        catch (HttpRequestException e) when (e.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
        {
            var retry = clock.GetUtcNow().UtcDateTime.AddMinutes(30);
            plan.Record(plan.Mail with { Retry = reader.RetryAt > retry ? reader.RetryAt : retry });
            return Results.StatusCode(429);
        }
        catch (Exception)
        {
            // Provider errors can contain account identifiers, URLs and tokens.
            return Results.StatusCode(502);
        }
        finally { gate.Release(); }
    }
}
