using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using App.Core.Accounts;
using App.Core.Providers;
using App.Core.Security;
using App.Core.Time;
using NodaTime;

namespace App.Mail.Accounts;

internal sealed record GoogleMailGrant(string ClientId, string? ClientSecret, string AccessToken, string RefreshToken, long ExpiresUtc);

/// <summary>Fixed Google endpoints, PKCE, ephemeral loopback redirect, and OS-store-only renewable grants.</summary>
public sealed class GoogleMailAuthorization(ISecretStore secrets, IAppClock clock, HttpClient? client = null) : IGoogleMailAuthorization, IDisposable
{
    private readonly HttpClient http = client ?? new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(20) };
    private readonly ConcurrentDictionary<string, SemaphoreSlim> gates = new();
    internal static string Base64Url(byte[] value) => Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    internal static string Challenge(string verifier) => Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
    private static string Form(IEnumerable<KeyValuePair<string, string>> values) => string.Join('&', values.Select(v => Uri.EscapeDataString(v.Key) + "=" + Uri.EscapeDataString(v.Value)));
    public async Task<string> AuthorizeAsync(string clientId, string? clientSecret, Func<Uri, Task> launchBrowser, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(clientId) || !clientId.EndsWith(".apps.googleusercontent.com", StringComparison.Ordinal) || clientId.Any(char.IsWhiteSpace)) throw new ArgumentException("AccountOAuthRegistrationRequired");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(TimeSpan.FromMinutes(3));
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32)); var state = Base64Url(RandomNumberGenerator.GetBytes(32));
        // Hold the OS-selected port throughout the flow; no HTTP.sys URL reservation or administrator rights.
        using var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start(); var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var redirect = new Uri($"http://127.0.0.1:{port}/");
        using var cancellation = timeout.Token.Register(listener.Stop);
        var callback = ReceiveAsync(listener, redirect, state, timeout.Token);
        var query = new Dictionary<string, string> { ["client_id"] = clientId, ["redirect_uri"] = redirect.AbsoluteUri, ["response_type"] = "code", ["scope"] = "https://mail.google.com/", ["access_type"] = "offline", ["prompt"] = "consent", ["code_challenge"] = Challenge(verifier), ["code_challenge_method"] = "S256", ["state"] = state };
        try
        {
            await launchBrowser(new Uri("https://accounts.google.com/o/oauth2/v2/auth?" + Form(query)));
            var code = await callback;
            var fields = new Dictionary<string, string> { ["client_id"] = clientId, ["code"] = code, ["code_verifier"] = verifier, ["redirect_uri"] = redirect.AbsoluteUri, ["grant_type"] = "authorization_code" };
            if (!string.IsNullOrWhiteSpace(clientSecret)) fields["client_secret"] = clientSecret;
            var grant = await ExchangeAsync(fields, clientId, clientSecret, null, timeout.Token);
            return JsonSerializer.Serialize(grant);
        }
        finally
        {
            listener.Stop();
            try { await callback; } catch (Exception e) when (e is SocketException or ObjectDisposedException or OperationCanceledException or ProviderException or IOException) { }
        }
    }
    private static async Task<string> ReceiveAsync(TcpListener listener, Uri redirect, string state, CancellationToken token)
    {
        try
        {
            using var connection = await listener.AcceptTcpClientAsync(token); await using var stream = connection.GetStream();
            try
            {
                var buffer = new byte[16384]; var count = 0; string header;
                while (true)
                {
                    if (count == buffer.Length) throw AuthenticationRequired();
                    var read = await stream.ReadAsync(buffer.AsMemory(count), token); if (read == 0) throw AuthenticationRequired(); count += read;
                    header = Encoding.ASCII.GetString(buffer, 0, count); if (header.Contains("\r\n\r\n", StringComparison.Ordinal)) break;
                }
                var line = header[..header.IndexOf("\r\n", StringComparison.Ordinal)].Split(' ');
                if (line.Length != 3 || line[0] != "GET" || line[2] is not ("HTTP/1.0" or "HTTP/1.1") || !line[1].StartsWith('/')) throw AuthenticationRequired();
                var uri = new Uri(redirect, line[1]);
                if (uri.Host != redirect.Host || uri.Port != redirect.Port || uri.AbsolutePath != "/") throw AuthenticationRequired();
                var code = ValidateCallback(uri, state);
                await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 204 No Content\r\nConnection: close\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nContent-Length: 0\r\n\r\n"), token); return code;
            }
            catch
            {
                try { await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 400 Bad Request\r\nConnection: close\r\nContent-Length: 0\r\n\r\n"), token); } catch (IOException) { }
                throw;
            }
        }
        catch (Exception e) when (token.IsCancellationRequested && e is SocketException or ObjectDisposedException) { throw new OperationCanceledException(token); }
    }
    internal static string ValidateCallback(Uri uri, string state)
    {
        if (uri.Query.Length > 8192) throw AuthenticationRequired();
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var field in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = field.Split('=', 2); if (pair.Length != 2 || !fields.TryAdd(WebUtility.UrlDecode(pair[0]), WebUtility.UrlDecode(pair[1]))) throw AuthenticationRequired();
        }
        if (!fields.TryGetValue("state", out var returned) || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(returned), Encoding.UTF8.GetBytes(state)) || fields.ContainsKey("error") || !fields.TryGetValue("code", out var code) || string.IsNullOrWhiteSpace(code) || code.Length > 2048) throw AuthenticationRequired();
        return code;
    }
    public string SetupAccessToken(string grant)
    {
        var value = Parse(grant); if (value.ExpiresUtc <= clock.GetCurrentInstant().ToUnixTimeMilliseconds()) throw AuthenticationRequired(); return value.AccessToken;
    }
    public async Task<string> GetAccessTokenAsync(string secretReference, CancellationToken token = default)
    {
        var gate = gates.GetOrAdd(secretReference, _ => new(1, 1)); await gate.WaitAsync(token);
        try
        {
            var grant = Parse(await secrets.GetAsync(secretReference, token) ?? "");
            if (grant.ExpiresUtc > clock.GetCurrentInstant().Plus(Duration.FromMinutes(1)).ToUnixTimeMilliseconds()) return grant.AccessToken;
            var fields = new Dictionary<string, string> { ["client_id"] = grant.ClientId, ["refresh_token"] = grant.RefreshToken, ["grant_type"] = "refresh_token" };
            if (!string.IsNullOrWhiteSpace(grant.ClientSecret)) fields["client_secret"] = grant.ClientSecret;
            var renewed = await ExchangeAsync(fields, grant.ClientId, grant.ClientSecret, grant.RefreshToken, token);
            await secrets.SetAsync(secretReference, JsonSerializer.Serialize(renewed), token); return renewed.AccessToken;
        }
        finally { gate.Release(); }
    }
    internal static GoogleMailGrant Parse(string value)
    {
        try
        {
            var grant = JsonSerializer.Deserialize<GoogleMailGrant>(value);
            return grant is not null && grant.ClientId?.EndsWith(".apps.googleusercontent.com", StringComparison.Ordinal) == true && !string.IsNullOrWhiteSpace(grant.AccessToken) && !string.IsNullOrWhiteSpace(grant.RefreshToken) ? grant : throw AuthenticationRequired();
        }
        catch (JsonException) { throw AuthenticationRequired(); }
    }
    private async Task<GoogleMailGrant> ExchangeAsync(Dictionary<string, string> fields, string clientId, string? clientSecret, string? refreshToken, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://oauth2.googleapis.com/token") { Content = new FormUrlEncodedContent(fields) };
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > 65536) throw AuthenticationRequired();
        await using var source = await response.Content.ReadAsStreamAsync(token); using var buffer = new Rendering.BoundedMemoryStream(65536); await source.CopyToAsync(buffer, token); buffer.Position = 0;
        using var json = await JsonDocument.ParseAsync(buffer, cancellationToken: token); var root = json.RootElement;
        if (!root.TryGetProperty("access_token", out var access) || !root.TryGetProperty("expires_in", out var expires) || !expires.TryGetInt64(out var seconds) || seconds is < 1 or > 86400 || root.TryGetProperty("token_type", out var type) && !string.Equals(type.GetString(), "Bearer", StringComparison.OrdinalIgnoreCase)) throw AuthenticationRequired();
        var refresh = root.TryGetProperty("refresh_token", out var renewal) ? renewal.GetString() : refreshToken;
        if (string.IsNullOrWhiteSpace(access.GetString()) || string.IsNullOrWhiteSpace(refresh)) throw AuthenticationRequired();
        return new(clientId, clientSecret, access.GetString()!, refresh, clock.GetCurrentInstant().Plus(Duration.FromSeconds(seconds)).ToUnixTimeMilliseconds());
    }
    private static ProviderException AuthenticationRequired() => new(ProviderErrorKind.Authentication, "AccountOAuthRequired");
    public void Dispose() { if (client is null) http.Dispose(); foreach (var gate in gates.Values) gate.Dispose(); }
}
