using System.Xml;
using System.Xml.Linq;
using App.Core.Accounts;
using MimeKit;

namespace App.Mail.Accounts;

public sealed class AccountDiscovery(IDiscoveryTransport transport, PublicSuffixDomains suffixes) : IAccountDiscovery
{
    public Task<AccountDiscoveryResult> DiscoverAsync(string email, CancellationToken token = default) => Task.Run<AccountDiscoveryResult>(async () =>
    {
        if (!MailboxAddress.TryParse(email, out var address) || address.Address != email.Trim()) throw new ArgumentException("AccountInvalidAddress");
        var domain = PublicSuffixDomains.Normalize(address.Domain);
        if (Uri.CheckHostName(domain) != UriHostNameType.Dns || !domain.Contains('.')) throw new ArgumentException("AccountInvalidAddress");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(TimeSpan.FromSeconds(35));
        try
        {
            foreach (var uri in DirectUris(domain))
                if (await TryAsync(uri, email, domain, timeout.Token) is { Count: > 0 } found) return new(found);
            IReadOnlyList<string> mx;
            try { mx = await transport.GetMxAsync(domain, timeout.Token); }
            catch (Exception e) when (e is not OperationCanceledException) { return new([]); }
            if (mx.Any(m => m.EndsWith(".mail.protection.outlook.com", StringComparison.OrdinalIgnoreCase))) return new([], true);
            foreach (var provider in mx.Select(suffixes.RegistrableDomain).Where(d => d is not null && d != domain).Distinct().Take(4))
                foreach (var uri in new[] { ProviderUri(provider!), IspUri(provider!) })
                    if (await TryAsync(uri, email, provider!, timeout.Token) is { Count: > 0 } found) return new(found);
            return new([]);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return new([]); }
    }, token);

    private static Uri ProviderUri(string domain) => new($"https://autoconfig.{domain}/mail/config-v1.1.xml");
    private static Uri IspUri(string domain) => new($"https://autoconfig.thunderbird.net/v1.1/{domain}");
    private static IEnumerable<Uri> DirectUris(string domain) => [ProviderUri(domain), new($"https://{domain}/.well-known/autoconfig/mail/config-v1.1.xml"), IspUri(domain)];

    private async Task<IReadOnlyList<DiscoveredAccount>> TryAsync(Uri uri, string email, string domain, CancellationToken token)
    {
        try { var xml = await transport.GetAsync(uri, token); return xml is null ? [] : Parse(xml, email, domain, uri.AbsoluteUri); }
        catch (Exception e) when (e is not OperationCanceledException) { return []; }
    }

    public static IReadOnlyList<DiscoveredAccount> Parse(string xml, string email, string expectedDomain, string source)
    {
        using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = DiscoveryTransport.MaximumBytes });
        var root = XDocument.Load(reader).Root;
        if (root?.Name != "clientConfig" || (string?)root.Attribute("version") != "1.1") return [];
        var provider = root.Element("emailProvider");
        if (provider is null || !provider.Elements("domain").Any(d => string.Equals(d.Value.Trim(), expectedDomain, StringComparison.OrdinalIgnoreCase))) return [];
        var results = new List<DiscoveredAccount>();
        foreach (var incoming in provider.Elements("incomingServer").Where(e => (string?)e.Attribute("type") == "imap").Take(8))
            foreach (var outgoing in provider.Elements("outgoingServer").Where(e => (string?)e.Attribute("type") == "smtp").Take(8))
            {
                var imap = Server(incoming, email); var smtp = Server(outgoing, email);
                if (imap is null || smtp is null || imap.Value.Auth != smtp.Value.Auth) continue;
                var config = new ImapAccountConfig(imap.Value.Host, imap.Value.Port, imap.Value.Ssl, imap.Value.User, imap.Value.Auth,
                    smtp.Value.Host, smtp.Value.Port, smtp.Value.Ssl, smtp.Value.User);
                if (config.IsValid) results.Add(new(config, source));
                if (results.Count == 16) return results;
            }
        return results;
    }

    private static (string Host, int Port, bool Ssl, string User, string Auth)? Server(XElement element, string email)
    {
        var host = ((string?)element.Element("hostname"))?.Trim() ?? "";
        if (Uri.CheckHostName(host) != UriHostNameType.Dns || !host.Contains('.') || host.Contains('%')) return null;
        if (!int.TryParse((string?)element.Element("port"), out var port) || port is < 1 or > 65535) return null;
        var tls = (string?)element.Element("socketType"); if (tls is not ("SSL" or "STARTTLS")) return null;
        var auth = element.Elements("authentication").Select(a => a.Value).FirstOrDefault(a => a is "OAuth2" or "password-cleartext" or "password-encrypted");
        if (auth is null) return null;
        var user = ((string?)element.Element("username") ?? "").Replace("%EMAILADDRESS%", email, StringComparison.Ordinal)
            .Replace("%EMAILLOCALPART%", email[..email.LastIndexOf('@')], StringComparison.Ordinal).Replace("%EMAILDOMAIN%", email[(email.LastIndexOf('@') + 1)..], StringComparison.Ordinal);
        if (string.IsNullOrWhiteSpace(user) || user.Contains('%') || user.Any(char.IsControl)) return null;
        return (host, port, tls == "SSL", user, auth == "OAuth2" ? "oauth2" : "password");
    }
}
