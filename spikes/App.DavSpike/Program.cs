using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using WebDAVClient;

// Test-only interoperability harness. Never accepts a hosted endpoint or writes user data.
var user = Required("WARAKA_DAV_USER"); var password = Required("WARAKA_DAV_PASSWORD");
var homes = new[] { Required("WARAKA_DAV_CALENDAR_HOME"), Required("WARAKA_DAV_CONTACT_HOME") };
using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false };
using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
http.DefaultRequestHeaders.ConnectionClose = true;
http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(user + ":" + password)));
for (var index = 0; index < homes.Length; index++)
{
    var home = new Uri(homes[index]);
    if (!home.IsLoopback || home.Scheme != "http" || !home.AbsolutePath.EndsWith('/')) throw new ArgumentException("Only explicit loopback test-server collection homes are accepted.");
    if (index == 0) using (var rejected = new HttpRequestMessage(HttpMethod.Get, home))
        {
            rejected.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(user + ":invalid-disposable-fixture")));
            using var response = await http.SendAsync(rejected, deadline.Token);
            if (response.StatusCode != HttpStatusCode.Unauthorized) throw new InvalidDataException("Invalid credentials were not rejected.");
        }
    var collection = new Uri(home, "waraka-spike-" + Guid.NewGuid().ToString("N") + "/");
    var calendar = index == 0;
    var create = calendar ? "<c:mkcalendar xmlns:c='urn:ietf:params:xml:ns:caldav'><d:set xmlns:d='DAV:'><d:prop><d:displayname>Waraka isolated fixture</d:displayname></d:prop></d:set></c:mkcalendar>"
        : "<d:mkcol xmlns:d='DAV:' xmlns:c='urn:ietf:params:xml:ns:carddav'><d:set><d:prop><d:resourcetype><d:collection/><c:addressbook/></d:resourcetype></d:prop></d:set></d:mkcol>";
    var created = false;
    try
    {
        using (var response = await Send(calendar ? "MKCALENDAR" : "MKCOL", collection, create, "application/xml")) { response.EnsureSuccessStatusCode(); created = true; }
        using var client = new DavClient(collection, http);
        (await client.PropFindAsync(DavPath.Root, cancellationToken: deadline.Token)).EnsureSucceeded();
        var resource = new Uri(collection, calendar ? "fixture.ics" : "fixture.vcf");
        var raw = calendar ? "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Byte10//Waraka Spike//EN\r\nBEGIN:VEVENT\r\nUID:waraka-controlled-fixture\r\nDTSTAMP:20261030T120000Z\r\nDTSTART:20261101T120000Z\r\nDTEND:20261101T130000Z\r\nSUMMARY:First fixture\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n"
            : "BEGIN:VCARD\r\nVERSION:3.0\r\nUID:waraka-controlled-fixture\r\nFN:First fixture\r\nN:fixture;First;;;\r\nEMAIL:fixture@example.test\r\nEND:VCARD\r\n";
        var mime = calendar ? "text/calendar" : "text/vcard";
        using (var response = await Send("PUT", resource, raw, mime, ifNoneMatch: "*")) response.EnsureSuccessStatusCode();
        using var first = await Send("GET", resource); first.EnsureSuccessStatusCode();
        var etag = first.Headers.ETag?.ToString() ?? throw new InvalidDataException("ETag missing.");
        var token = await SyncToken(collection);
        using (var stale = await Send("PUT", resource, raw, mime, ifMatch: "\"stale-fixture\""))
            if (stale.StatusCode != HttpStatusCode.PreconditionFailed) throw new InvalidDataException("Stale ETag accepted.");
        using (var update = await Send("PUT", resource, raw.Replace("First fixture", "Updated fixture", StringComparison.Ordinal), mime, ifMatch: etag)) update.EnsureSuccessStatusCode();
        var delta = await Sync(collection, token);
        if (!delta.Descendants(XName.Get("href", "DAV:")).Any(e => e.Value.Contains("fixture.", StringComparison.Ordinal))) throw new InvalidDataException("Updated resource absent from delta.");
        using var updated = await Send("GET", resource); updated.EnsureSuccessStatusCode();
        if (!(await updated.Content.ReadAsStringAsync(deadline.Token)).Contains("Updated fixture", StringComparison.Ordinal)) throw new InvalidDataException("Round trip lost content.");
        token = await SyncToken(collection);
        using (var deleted = await Send("DELETE", resource, ifMatch: updated.Headers.ETag?.ToString())) deleted.EnsureSuccessStatusCode();
        var removal = await Sync(collection, token);
        if (!removal.Descendants(XName.Get("status", "DAV:")).Any(e => e.Value.Contains("404", StringComparison.Ordinal))) throw new InvalidDataException("Deletion absent from delta.");
        Console.WriteLine(calendar ? "PASS CalDAV collection, candidate PROPFIND, CRUD, ETag conflict, update/deletion sync-token reports." : "PASS CardDAV collection, candidate PROPFIND, CRUD, ETag conflict, update/deletion sync-token reports.");
    }
    finally { if (created) { using var cleanup = await Send("DELETE", collection); cleanup.EnsureSuccessStatusCode(); } }
}
string Required(string name) => Environment.GetEnvironmentVariable(name) ?? throw new ArgumentException("Missing " + name);
async Task<HttpResponseMessage> Send(string method, Uri uri, string? body = null, string? type = null, string? ifMatch = null, string? ifNoneMatch = null)
{
    if (!uri.IsLoopback) throw new ArgumentException("Loopback only.");
    using var request = new HttpRequestMessage(new HttpMethod(method), uri);
    if (body is not null) request.Content = new StringContent(body, Encoding.UTF8, type ?? "application/xml");
    if (ifMatch is not null) request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
    if (ifNoneMatch is not null) request.Headers.TryAddWithoutValidation("If-None-Match", ifNoneMatch);
    if (method is "PROPFIND" or "REPORT") request.Headers.Add("Depth", method == "PROPFIND" ? "0" : "1");
    return await http.SendAsync(request, deadline.Token);
}
async Task<XDocument> Xml(HttpResponseMessage response)
{
    response.EnsureSuccessStatusCode();
    await using var stream = await response.Content.ReadAsStreamAsync(deadline.Token);
    using var reader = XmlReader.Create(stream, new XmlReaderSettings { Async = true, DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 1024 * 1024 });
    return await XDocument.LoadAsync(reader, LoadOptions.None, deadline.Token);
}
async Task<string> SyncToken(Uri uri)
{
    using var response = await Send("PROPFIND", uri, "<d:propfind xmlns:d='DAV:'><d:prop><d:sync-token/></d:prop></d:propfind>");
    return (await Xml(response)).Descendants(XName.Get("sync-token", "DAV:")).FirstOrDefault()?.Value ?? throw new InvalidDataException("Sync token missing.");
}
async Task<XDocument> Sync(Uri uri, string token)
{
    var xml = new XElement(XName.Get("sync-collection", "DAV:"), new XElement(XName.Get("sync-token", "DAV:"), token), new XElement(XName.Get("sync-level", "DAV:"), "1"), new XElement(XName.Get("prop", "DAV:"), new XElement(XName.Get("getetag", "DAV:"))));
    using var response = await Send("REPORT", uri, xml.ToString(SaveOptions.DisableFormatting)); return await Xml(response);
}
