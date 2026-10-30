using System.Net;
using App.Mail.Accounts;

namespace App.IntegrationTests;

public sealed class AccountDiscoveryTests
{
    private static string Xml(string domain = "example.test", string tls = "SSL", string auth = "password-cleartext") => $"""
        <clientConfig version="1.1"><emailProvider id="provider"><domain>{domain}</domain>
        <incomingServer type="imap"><hostname>imap.provider.test</hostname><port>993</port><socketType>{tls}</socketType><authentication>{auth}</authentication><username>%EMAILLOCALPART%</username></incomingServer>
        <outgoingServer type="smtp"><hostname>smtp.provider.test</hostname><port>587</port><socketType>STARTTLS</socketType><authentication>{auth}</authentication><username>%EMAILADDRESS%</username></outgoingServer>
        </emailProvider></clientConfig>
        """;
    [Fact]
    public async Task ProviderWinsAndPlaceholdersNeverLeaveDevice()
    {
        var transport = new Fixture { Response = uri => uri.Host == "autoconfig.example.test" ? Xml() : null };
        var result = await new AccountDiscovery(transport, new()).DiscoverAsync("alice@example.test");
        var settings = Assert.Single(result.Candidates); Assert.Equal("alice", settings.Configuration.UserName); Assert.Equal("alice@example.test", settings.Configuration.SmtpUserName);
        Assert.Equal("password", settings.Configuration.AuthenticationType); Assert.False(settings.Configuration.SmtpUseSsl);
        Assert.Single(transport.Requests); Assert.False(transport.MxQueried);
        Assert.All(transport.Requests, r => { Assert.DoesNotContain("alice", r.AbsoluteUri); Assert.Empty(r.Query); });
    }
    [Fact]
    public async Task IspdbFollowsBothProviderLocations()
    {
        var transport = new Fixture { Response = uri => uri.Host == "autoconfig.thunderbird.net" ? Xml() : null };
        var result = await new AccountDiscovery(transport, new()).DiscoverAsync("alice@example.test");
        Assert.Single(result.Candidates); Assert.Equal(3, transport.Requests.Count);
        Assert.Equal("/.well-known/autoconfig/mail/config-v1.1.xml", transport.Requests[1].AbsolutePath);
        Assert.Equal("/v1.1/example.test", transport.Requests[2].AbsolutePath);
    }
    [Fact]
    public async Task MxFallbackUsesRegistrableProviderDomainAndNeverCoUk()
    {
        var transport = new Fixture { Mx = ["mx.provider.co.uk"], Response = uri => uri.Host == "autoconfig.provider.co.uk" ? Xml("provider.co.uk") : null };
        Assert.Single((await new AccountDiscovery(transport, new()).DiscoverAsync("alice@example.test")).Candidates);
        Assert.Equal("autoconfig.provider.co.uk", transport.Requests.Last().Host); Assert.Equal(4, transport.Requests.Count);
    }
    [Fact]
    public async Task Microsoft365MxRoutesToGraph()
    {
        var transport = new Fixture { Mx = ["example-test.mail.protection.outlook.com"] };
        var result = await new AccountDiscovery(transport, new()).DiscoverAsync("alice@example.test");
        Assert.True(result.RequiresGraph); Assert.Empty(result.Candidates);
    }
    [Theory]
    [InlineData("plain", "password-cleartext")]
    [InlineData("SSL", "none")]
    [InlineData("STARTTLS", "GSSAPI")]
    public void UnsupportedOrPlaintextConfigurationsAreRejected(string tls, string auth) => Assert.Empty(AccountDiscovery.Parse(Xml(tls: tls, auth: auth), "alice@example.test", "example.test", "fixture"));
    [Fact]
    public void WrongDomainAndUnresolvedPlaceholdersAreRejected()
    {
        Assert.Empty(AccountDiscovery.Parse(Xml("different.test"), "alice@example.test", "example.test", "fixture"));
        Assert.Empty(AccountDiscovery.Parse(Xml().Replace("%EMAILLOCALPART%", "%UNKNOWN%"), "alice@example.test", "example.test", "fixture"));
    }
    [Fact]
    public async Task HostileXmlAndOversizedInputFallBackWithoutLeakingException()
    {
        var fixture = new Fixture { Response = _ => "<!DOCTYPE clientConfig [<!ENTITY x SYSTEM 'file:///secret'>]><clientConfig>&x;</clientConfig>" };
        Assert.Empty((await new AccountDiscovery(fixture, new()).DiscoverAsync("alice@example.test")).Candidates);
        Assert.Throws<System.Xml.XmlException>(() => AccountDiscovery.Parse(new string('x', DiscoveryTransport.MaximumBytes + 1), "a@example.test", "example.test", "fixture"));
    }
    [Fact]
    public async Task CancellationAndNoMatchDoNotAuthenticateOrSave()
    {
        using var cancel = new CancellationTokenSource(); cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new AccountDiscovery(new Fixture(), new()).DiscoverAsync("alice@example.test", cancel.Token));
        Assert.Empty((await new AccountDiscovery(new Fixture(), new()).DiscoverAsync("alice@example.test")).Candidates);
    }
    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("10.0.0.1")]
    [InlineData("169.254.169.254")]
    [InlineData("192.168.1.1")]
    [InlineData("172.16.0.1")]
    [InlineData("100.64.0.1")]
    [InlineData("::1")]
    [InlineData("fc00::1")]
    [InlineData("::ffff:127.0.0.1")]
    public void DiscoveryRejectsNonPublicAddresses(string value) => Assert.False(DiscoveryTransport.IsPublicAddress(IPAddress.Parse(value)));
    [Theory]
    [InlineData("mail.example.co.uk", "example.co.uk")]
    [InlineData("a.b.ck", "a.b.ck")]
    [InlineData("x.www.ck", "www.ck")]
    [InlineData("co.uk", null)]
    public void PublicSuffixMatchingSupportsExceptionsAndWildcards(string value, string? expected) => Assert.Equal(expected, new PublicSuffixDomains("co.uk\n*.ck\n!www.ck").RegistrableDomain(value));
    private sealed class Fixture : IDiscoveryTransport
    {
        public Func<Uri, string?> Response { get; init; } = _ => null;
        public List<Uri> Requests { get; } = []; public IReadOnlyList<string> Mx { get; init; } = []; public bool MxQueried { get; private set; }
        public Task<string?> GetAsync(Uri uri, CancellationToken token) { token.ThrowIfCancellationRequested(); Requests.Add(uri); return Task.FromResult(Response(uri)); }
        public Task<IReadOnlyList<string>> GetMxAsync(string domain, CancellationToken token) { MxQueried = true; return Task.FromResult(Mx); }
    }
}
