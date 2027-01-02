using JobRadar.Api.Features.Alerts;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobRadar.Api.Features.Outlook;
using Xunit;

public class OutlookTests
{
    private const string Owner = "owner@example.invalid";
    private const string Other = "source@example.invalid";
    private const string Delta = "https://graph.microsoft.com/v1.0/me/mailFolders/InboxId/messages/delta?$deltatoken=end";
    private const string Next = "https://graph.microsoft.com/v1.0/me/mailFolders('InboxId')/messages/delta?$skiptoken=next";

    private sealed class Graph(params HttpResponseMessage[] responses) : HttpMessageHandler
    {
        public readonly List<Uri> Calls = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Equal("graph.microsoft.com", request.RequestUri!.Host);
            Calls.Add(request.RequestUri);
            return Task.FromResult(responses[Calls.Count - 1]);
        }
    }

    private static HttpResponseMessage Json(object value) => new() { Content = JsonContent.Create(value) };
    private static HttpResponseMessage Folder() => Json(new { id = "InboxId" });
    private static HttpResponseMessage Page(string link, bool more, params object[] messages) =>
        Json(new Dictionary<string, object> { ["value"] = messages, [more ? "@odata.nextLink" : "@odata.deltaLink"] = link });

    private static object Mail(string from = Other, string sender = Other, string subject = "Example",
        bool draft = false, string folder = "InboxId", string header = "Other") => new
    {
        id = Guid.NewGuid().ToString(), parentFolderId = folder, isDraft = draft, subject,
        from = new { emailAddress = new { address = from } },
        sender = new { emailAddress = new { address = sender } },
        internetMessageHeaders = new[] { new { name = header, value = "1" } }
    };

    [Fact]
    public async Task OnlyRecognizedAlertsTriggerBodyReads()
    {
        const string sender = "alerts@jobs.linkedin.com";
        object Alert(string id, string subject) => new
        {
            id, parentFolderId = "InboxId", isDraft = false, subject,
            from = new { emailAddress = new { address = sender } },
            sender = new { emailAddress = new { address = sender } },
            body = new { contentType = "text", content = "Design\nhttps://www.linkedin.com/jobs/view/42" }
        };
        var graph = new Graph(Folder(), Page(Delta, false, Mail(), Alert("a", "[JobRadar] jobs"),
            Alert("b", "Interview"), Alert("c", "New jobs")), Json(Alert("c", "New jobs")));
        using var http = new HttpClient(graph);
        var items = new List<Opening>();
        var page = await new InboxReader(http).Check("synthetic", Owner, null, default, items);
        Assert.Equal(3, graph.Calls.Count);
        Assert.EndsWith("/messages/c", graph.Calls.Last().AbsolutePath);
        Assert.DoesNotContain("body", graph.Calls[1].Query);
        Assert.Equal("42", Assert.Single(items).Key);
        Assert.Equal(3, page.Ignored);
    }

    [Fact]
    public async Task IgnoresReportsOutgoingDraftsAndOtherFoldersAcrossPages()
    {
        var graph = new Graph(Folder(), Page(Next, true, Mail(), Mail(from: Owner.ToUpperInvariant()),
            Mail(sender: Owner), Mail(subject: "Re: [jobradar] summary"), Mail(header: "x-jobradar-report"),
            Mail(draft: true), Mail(folder: "sentitems"), new { id = "missing" },
            new Dictionary<string, object> { ["@removed"] = new { reason = "deleted" } }),
            Folder(), Page(Delta, false));
        using var http = new HttpClient(graph);
        var reader = new InboxReader(http);
        var first = await reader.Check("synthetic", Owner, null, default);
        Assert.Equal(new InboxPage(1, 8, true, Next), first);
        Assert.Equal("/v1.0/me/mailFolders/inbox", graph.Calls[0].AbsolutePath);
        Assert.DoesNotContain("body", graph.Calls[1].Query);
        Assert.Equal(new InboxPage(0, 0, false, Delta), await reader.Check("synthetic", Owner, first.Cursor, default));
        Assert.Equal(Next, graph.Calls[3].AbsoluteUri);
    }

    [Theory]
    [InlineData("https://example.invalid/v1.0/me/mailFolders/InboxId/messages/delta?x")]
    [InlineData("https://graph.microsoft.com/v1.0/me/mailFolders/sentitems/messages/delta?x")]
    [InlineData("https://graph.microsoft.com/v1.0/me/messages?x")]
    [InlineData("http://graph.microsoft.com/v1.0/me/mailFolders/InboxId/messages/delta?x")]
    public async Task RejectsUnexpectedContinuationBeforeFollowingIt(string link)
    {
        var graph = new Graph(Folder(), Page(link, true));
        using var http = new HttpClient(graph);
        await Assert.ThrowsAsync<InvalidDataException>(() => new InboxReader(http).Check("synthetic", Owner, null, default));
        Assert.Equal(2, graph.Calls.Count);
    }

    [Fact]
    public async Task ExpiredCursorRestartsOnlyInboxAndThrottlingStops()
    {
        var graph = new Graph(Folder(), new(HttpStatusCode.Gone), Page(Delta, false),
            Folder(), new(HttpStatusCode.TooManyRequests));
        using var http = new HttpClient(graph);
        var reader = new InboxReader(http);
        Assert.False((await reader.Check("synthetic", Owner, Next, default)).More);
        Assert.Contains("$select", graph.Calls[2].Query);
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => reader.Check("synthetic", Owner, Delta, default));
        Assert.Equal(HttpStatusCode.TooManyRequests, error.StatusCode);
        Assert.Equal(5, graph.Calls.Count);
    }

    [Fact]
    public void ProtectsAccountCacheAndCursorsOnWindows()
    {
        if (!OperatingSystem.IsWindows()) return;
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var vault = new WindowsVault(root.FullName);
            vault.Write(new("client", "account", Owner, [1, 2, 3], new() { ["inbox:diagnostic"] = Delta }));
            var bytes = File.ReadAllBytes(Directory.GetFiles(root.FullName, "*", SearchOption.AllDirectories).Single());
            Assert.Equal(-1, bytes.AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(Owner)));
            Assert.Equal(Delta, new WindowsVault(root.FullName).Read().Cursors["inbox:diagnostic"]);
            vault.Clear();
            Assert.False(vault.Exists);
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public async Task MissingRegistrationDoesNotLaunchSignIn()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            await using var app = Program.CreateApp(["--Outlook:ClientId="], dataDirectory: root.FullName);
            await app.StartAsync();
            using var http = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            var status = await http.GetFromJsonAsync<JsonElement>("/api/outlook");
            Assert.False(status.GetProperty("configured").GetBoolean());
            Assert.False(status.GetProperty("linked").GetBoolean());
            using var response = await http.PostAsJsonAsync("/api/outlook/connect", new { address = Owner });
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Empty(root.GetFiles("*", SearchOption.AllDirectories));
            await app.StopAsync();
        }
        finally { root.Delete(true); }
    }
}
