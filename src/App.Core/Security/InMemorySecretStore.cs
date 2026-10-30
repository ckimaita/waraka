namespace App.Core.Security;

public sealed class InMemorySecretStore : ISecretStore
{
    private readonly Dictionary<string, string> secrets = new(StringComparer.Ordinal);
    private readonly object gate = new();

    public Task SetAsync(string key, string secret, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(secret);
        lock (gate) secrets[key] = secret;
        return Task.CompletedTask;
    }

    public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        lock (gate) return Task.FromResult(secrets.TryGetValue(key, out var secret) ? secret : null);
    }

    public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        lock (gate) secrets.Remove(key);
        return Task.CompletedTask;
    }
}
