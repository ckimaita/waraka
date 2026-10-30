using System.Net;
using System.Net.Sockets;
using DnsClient;

namespace App.Mail.Accounts;

public interface IDiscoveryTransport
{
    Task<string?> GetAsync(Uri uri, CancellationToken token);
    Task<IReadOnlyList<string>> GetMxAsync(string domain, CancellationToken token);
}

public sealed class DiscoveryTransport : IDiscoveryTransport, IDisposable
{
    public const int MaximumBytes = 1_048_576;
    private readonly HttpClient http;
    private readonly Lazy<LookupClient> dns = new(() => new(new LookupClientOptions { Timeout = TimeSpan.FromSeconds(3), Retries = 0, UseCache = false }));
    public DiscoveryTransport()
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false,
            ConnectTimeout = TimeSpan.FromSeconds(4),
            ConnectCallback = ConnectPublicAsync
        };
        http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(6) };
    }

    public static bool IsPublicAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address)) return false;
        var bytes = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
            return bytes[0] is not (0 or 10 or 127) && bytes[0] < 224 &&
                !(bytes[0] == 169 && bytes[1] == 254) && !(bytes[0] == 172 && bytes[1] is >= 16 and <= 31) &&
                !(bytes[0] == 192 && bytes[1] == 168) && !(bytes[0] == 100 && bytes[1] is >= 64 and <= 127) &&
                !(bytes[0] == 192 && bytes[1] == 0 && bytes[2] == 0) && !(bytes[0] == 198 && bytes[1] is 18 or 19);
        // Global unicast only; excludes unspecified, link-local, ULA, multicast and IPv4 translation ranges.
        return bytes.Length == 16 && (bytes[0] & 0xe0) == 0x20;
    }

    private static async ValueTask<Stream> ConnectPublicAsync(SocketsHttpConnectionContext context, CancellationToken token)
    {
        var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, token);
        if (addresses.Length == 0 || addresses.Any(a => !IsPublicAddress(a))) throw new HttpRequestException("DiscoveryAddressRejected");
        foreach (var address in addresses)
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            try { await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), token); return new NetworkStream(socket, true); }
            catch (SocketException) { socket.Dispose(); }
            catch { socket.Dispose(); throw; }
        }
        throw new HttpRequestException("DiscoveryConnectionFailed");
    }

    public async Task<string?> GetAsync(Uri uri, CancellationToken token)
    {
        var host = uri.IdnHost;
        for (var hop = 0; hop < 3; hop++)
        {
            if (uri.Scheme != "https" || uri.Port != 443 || uri.IdnHost != host || uri.UserInfo.Length != 0 || uri.Query.Length != 0) return null;
            using var response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token);
            if ((int)response.StatusCode is >= 300 and <= 399)
            {
                if (response.Headers.Location is not { } location) return null;
                uri = new Uri(uri, location); continue;
            }
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaximumBytes) return null;
            await using var source = await response.Content.ReadAsStreamAsync(token);
            using var destination = new MemoryStream(); var buffer = new byte[8192];
            while (true)
            {
                var count = await source.ReadAsync(buffer, token); if (count == 0) break;
                if (destination.Length + count > MaximumBytes) return null;
                await destination.WriteAsync(buffer.AsMemory(0, count), token);
            }
            return System.Text.Encoding.UTF8.GetString(destination.ToArray());
        }
        return null;
    }

    public async Task<IReadOnlyList<string>> GetMxAsync(string domain, CancellationToken token)
    {
        var result = await dns.Value.QueryAsync(domain, QueryType.MX, cancellationToken: token);
        return result.Answers.MxRecords().OrderBy(r => r.Preference).Take(8).Select(r => r.Exchange.Value.TrimEnd('.')).ToArray();
    }
    public void Dispose() => http.Dispose();
}
