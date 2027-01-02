using JobRadar.Api.Features.Alerts;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Serialization;

namespace JobRadar.Api.Features.Outlook;

// Checkpoints are independent for diagnostic and import consumers.
public sealed record InboxPage(int Accepted, int Ignored, bool More, string Cursor);
public sealed class InboxReader(HttpClient http)
{
    public DateTime? RetryAt { get; private set; }
    private const string Graph = "https://graph.microsoft.com/v1.0/me/mailFolders/";
    private sealed record Folder(string Id);
    private sealed record MailAddress(string? Address);
    private sealed record Person(MailAddress? EmailAddress);
    private sealed record Header(string? Name, string? Value);
    private sealed record Body(string? ContentType, string? Content);
    private sealed record Message(string? Id, string? ParentFolderId, bool? IsDraft, string? Subject,
        Person? From, Person? Sender, Header[]? InternetMessageHeaders,
        [property: JsonPropertyName("@removed")] object? Removed, Body? Body, DateTimeOffset? ReceivedDateTime);
    private sealed record Page(Message[]? Value,
        [property: JsonPropertyName("@odata.nextLink")] string? Next,
        [property: JsonPropertyName("@odata.deltaLink")] string? Delta);

    private async Task<T> Get<T>(string url, string token, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("Prefer", "odata.maxpagesize=25");
        using var response = await http.SendAsync(request, ct);
        var retry = response.Headers.RetryAfter;
        RetryAt = retry?.Date?.UtcDateTime ?? DateTime.UtcNow + retry?.Delta;
        if (response.StatusCode != HttpStatusCode.OK)
            throw new HttpRequestException("Mailbox read unavailable.", null, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<T>(ct) ?? throw new InvalidDataException();
    }

    private static bool Incoming(Message row, string owner, string folder)
    {
        if (row.Removed != null || row.IsDraft != false || row.ParentFolderId != folder ||
            string.IsNullOrWhiteSpace(row.Id) || string.IsNullOrWhiteSpace(row.Subject)) return false;
        foreach (var person in new[] { row.From, row.Sender })
        {
            var address = person?.EmailAddress?.Address?.Trim();
            if (string.IsNullOrEmpty(address) || address.Equals(owner, StringComparison.OrdinalIgnoreCase))
                return false;
        }
        return !row.Subject.Contains("[JobRadar]", StringComparison.OrdinalIgnoreCase) &&
            row.InternetMessageHeaders?.Any(h =>
                string.Equals(h.Name, "X-JobRadar-Report", StringComparison.OrdinalIgnoreCase)) != true;
    }

    private static AlertSource? Identify(Message message) => AlertParser.Identify(
        message.From?.EmailAddress?.Address, message.Sender?.EmailAddress?.Address, message.Subject);

    private static void Validate(string link, string id)
    {
        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            uri.Host != "graph.microsoft.com" || !uri.IsDefaultPort || uri.UserInfo != "" ||
            uri.Fragment != "" || uri.Query.Length < 2) throw new InvalidDataException();
        var path = Uri.UnescapeDataString(uri.AbsolutePath);
        if (path != $"/v1.0/me/mailFolders/{id}/messages/delta" &&
            path != $"/v1.0/me/mailFolders('{id}')/messages/delta") throw new InvalidDataException();
    }

    public async Task<InboxPage> Check(string token, string owner, string? cursor, CancellationToken ct,
        List<Opening>? alerts = null, List<RecruitmentMessage>? updates = null)
    {
        var folder = await Get<Folder>(Graph + "inbox?$select=id", token, ct);
        if (string.IsNullOrWhiteSpace(folder.Id) || folder.Id.Any(c => !char.IsAsciiLetterOrDigit(c)
            && c is not ('-' or '_' or '=' or '+' or '/'))) throw new InvalidDataException();
        var first = Graph + Uri.EscapeDataString(folder.Id) +
            "/messages/delta?$select=id,parentFolderId,isDraft,subject,from,sender,internetMessageHeaders";
        if (updates != null) first += ",receivedDateTime";
        var url = cursor ?? first;
        Validate(url, folder.Id);
        Page page;
        try { page = await Get<Page>(url, token, ct); }
        catch (HttpRequestException e) when (cursor != null && e.StatusCode == HttpStatusCode.Gone)
        {
            page = await Get<Page>(first, token, ct);
        }
        if (page.Value == null || (page.Next == null) == (page.Delta == null)) throw new InvalidDataException();
        var next = page.Next ?? page.Delta!;
        Validate(next, folder.Id);
        var accepted = 0;
        foreach (var row in page.Value)
        {
            if (!Incoming(row, owner, folder.Id)) continue;
            if (alerts != null)
            {
                if (Identify(row) is not { } provider || row.Id is "." or "..") continue;
                var messageUrl = Graph + Uri.EscapeDataString(folder.Id) + "/messages/" +
                    Uri.EscapeDataString(row.Id!) + "?$select=id,parentFolderId,isDraft,subject,from,sender,internetMessageHeaders,body";
                Message message;
                try { message = await Get<Message>(messageUrl, token, ct); }
                catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.NotFound) { continue; }
                if (row.Id != message.Id || !Incoming(message, owner, folder.Id) || Identify(message) != provider ||
                    message.Body is not { ContentType: { } type, Content: { } content }) continue;
                var jobs = AlertParser.Parse(provider, type, content);
                if (jobs.Count == 0) continue;
                alerts.AddRange(jobs);
            }
            if (updates != null)
            {
                if (!RecruitmentUpdates.Candidate(row.Subject!) || row.Id is "." or "..") continue;
                var messageUrl = Graph + Uri.EscapeDataString(folder.Id) + "/messages/" +
                    Uri.EscapeDataString(row.Id!) + "?$select=id,parentFolderId,isDraft,subject,from,sender,internetMessageHeaders,body,receivedDateTime";
                Message message;
                try { message = await Get<Message>(messageUrl, token, ct); }
                catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.NotFound) { continue; }
                if (row.Id != message.Id || !Incoming(message, owner, folder.Id) ||
                    message.Body is not { ContentType: { } type, Content: { } content }) continue;
                var update = RecruitmentUpdates.Parse(message.Subject!, message.From?.EmailAddress?.Address,
                    message.Sender?.EmailAddress?.Address, message.ReceivedDateTime, type, content);
                if (update == null) continue;
                updates.Add(update);
            }
            accepted++;
        }
        return new(accepted, page.Value.Length - accepted, page.Next != null, next);
    }
}
