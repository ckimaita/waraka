using System.Net;
using System.Text;
using System.Text.Json;
using App.Core.Providers;
using App.Core.Security;
using App.Core.Time;
using App.Mail.Accounts;
using NodaTime;

namespace App.IntegrationTests;

public sealed class GoogleMailAuthorizationTests
{
    private const string ClientId = "controlled.apps.googleusercontent.com";
    [Fact]
    public void PkceMatchesRfc7636Vector() => Assert.Equal("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM", GoogleMailAuthorization.Challenge("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"));
    [Theory]
    [InlineData("?code=secret&state=wrong")]
    [InlineData("?code=secret&state=expected&state=expected")]
    [InlineData("?error=denied&state=expected")]
    [InlineData("?state=expected")]
    public void CallbackRejectsWrongStateDuplicatesAndDenialWithoutDisclosingCode(string query)
    {
        var exception = Assert.Throws<ProviderException>(() => GoogleMailAuthorization.ValidateCallback(new("http://127.0.0.1/" + query), "expected"));
        Assert.DoesNotContain("secret", exception.Message);
    }
    [Fact]
    public async Task ExpiredGrantRefreshesOnceAcrossConcurrentReadersAndStaysInSecretStore()
    {
        var secrets = new InMemorySecretStore(); var handler = new Endpoint(); using var http = new HttpClient(handler); using var oauth = new GoogleMailAuthorization(secrets, new Clock(), http);
        await secrets.SetAsync("reference", JsonSerializer.Serialize(new GoogleMailGrant(ClientId, "client-secret", "expired", "refresh-secret", 0)));
        var values = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => oauth.GetAccessTokenAsync("reference")));
        Assert.All(values, value => Assert.Equal("renewed-token", value)); Assert.Equal(1, handler.Calls);
        var saved = GoogleMailAuthorization.Parse((await secrets.GetAsync("reference"))!); Assert.Equal("refresh-secret", saved.RefreshToken); Assert.True(saved.ExpiresUtc > 0);
        Assert.Empty(handler.Uri!.Query); Assert.Equal("https://oauth2.googleapis.com/token", handler.Uri.AbsoluteUri); Assert.Contains("grant_type=refresh_token", handler.Form);
    }
    [Fact]
    public async Task RevokedRefreshReturnsAuthenticationRequiredAndPreservesStoredGrant()
    {
        var secrets = new InMemorySecretStore(); var original = JsonSerializer.Serialize(new GoogleMailGrant(ClientId, null, "expired", "refresh", 0)); await secrets.SetAsync("reference", original);
        using var http = new HttpClient(new Endpoint { Fail = true }); using var oauth = new GoogleMailAuthorization(secrets, new Clock(), http);
        var error = await Assert.ThrowsAsync<ProviderException>(() => oauth.GetAccessTokenAsync("reference")); Assert.Equal(ProviderErrorKind.Authentication, error.Kind); Assert.Equal(original, await secrets.GetAsync("reference"));
    }
    [Fact]
    public async Task AuthorizationUsesLoopbackPkceAndDoesNotPersistBeforeAccountApproval()
    {
        var secrets = new InMemorySecretStore(); var handler = new Endpoint(); using var http = new HttpClient(handler); using var oauth = new GoogleMailAuthorization(secrets, new Clock(), http);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10)); string? verifierChallenge = null;
        var grant = await oauth.AuthorizeAsync(ClientId, "client-secret", async uri =>
        {
            Assert.Equal("accounts.google.com", uri.Host);
            var fields = uri.Query.TrimStart('?').Split('&').Select(x => x.Split('=', 2)).ToDictionary(x => WebUtility.UrlDecode(x[0]), x => WebUtility.UrlDecode(x[1]));
            verifierChallenge = fields["code_challenge"]; Assert.Equal("S256", fields["code_challenge_method"]); Assert.DoesNotContain("client-secret", uri.AbsoluteUri);
            var callback = new Uri(fields["redirect_uri"]); Assert.Equal("127.0.0.1", callback.Host);
            using var browser = new HttpClient(new SocketsHttpHandler { UseProxy = false }); using var response = await browser.GetAsync(new Uri(callback, "?state=" + Uri.EscapeDataString(fields["state"]) + "&code=controlled-code"), timeout.Token);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }, timeout.Token);
        Assert.Equal("renewed-token", oauth.SetupAccessToken(grant)); Assert.Null(await secrets.GetAsync("reference"));
        var form = handler.Form!.Split('&').Select(x => x.Split('=', 2)).ToDictionary(x => WebUtility.UrlDecode(x[0]), x => WebUtility.UrlDecode(x[1]));
        Assert.Equal(verifierChallenge, GoogleMailAuthorization.Challenge(form["code_verifier"])); Assert.Equal("controlled-code", form["code"]);
    }
    private sealed class Clock : IAppClock { public Instant GetCurrentInstant() => Instant.FromUnixTimeSeconds(1_700_000_000); }
    private sealed class Endpoint : HttpMessageHandler
    {
        public int Calls; public Uri? Uri; public string? Form; public bool Fail;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++; Uri = request.RequestUri; Form = await request.Content!.ReadAsStringAsync(token);
            await Task.Delay(5, token);
            return new(Fail ? HttpStatusCode.BadRequest : HttpStatusCode.OK) { Content = new StringContent(Fail ? "{\"error\":\"invalid_grant\"}" : "{\"access_token\":\"renewed-token\",\"refresh_token\":\"refresh-secret\",\"token_type\":\"Bearer\",\"expires_in\":3600}", Encoding.UTF8, "application/json") };
        }
    }
}
