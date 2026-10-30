namespace App.Core.Accounts;

public interface IGoogleMailAuthorization
{
    Task<string> AuthorizeAsync(string clientId, string? clientSecret, Func<Uri, Task> launchBrowser, CancellationToken token = default);
    Task<string> GetAccessTokenAsync(string secretReference, CancellationToken token = default);
    string SetupAccessToken(string grant);
}
