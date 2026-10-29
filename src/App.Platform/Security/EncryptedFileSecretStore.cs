using System.Text;
using System.Text.Json;
using App.Core.Security;
using App.Platform.Paths;

namespace App.Platform.Security;

public sealed class EncryptedFileSecretStore : ISecretStore
{
    private readonly string filePath;
    private readonly IDataProtector protector;
    private readonly SemaphoreSlim fileLock = new(1, 1);
    private Dictionary<string, string>? cachedStore;

    public EncryptedFileSecretStore(IAppPaths paths, IDataProtector? protector = null)
        : this(paths.SecretsFile, protector)
    {
    }

    public EncryptedFileSecretStore(string filePath, IDataProtector? protector = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        this.filePath = filePath;
        this.protector = protector ?? (OperatingSystem.IsWindows()
            ? new DpapiDataProtector()
            : throw new PlatformNotSupportedException(
                "OS-native secret storage on this platform requires a native keyring/Secret Service adapter."));
    }

    public async Task<IReadOnlyList<string>> GetReferencesAsync(CancellationToken token = default)
    {
        await fileLock.WaitAsync(token);
        try { return (await ReadStoreUnlockedAsync(token)).Keys.ToArray(); }
        finally { fileLock.Release(); }
    }

    public async Task SetAsync(string key, string secret, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(secret);

        await fileLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var map = await ReadStoreUnlockedAsync(cancellationToken).ConfigureAwait(false);
            var plainBytes = Encoding.UTF8.GetBytes(secret);
            var cipherBytes = protector.Protect(plainBytes);
            map[key] = Convert.ToBase64String(cipherBytes);
            await WriteStoreUnlockedAsync(map, cancellationToken).ConfigureAwait(false);
            cachedStore = map;
        }
        finally
        {
            fileLock.Release();
        }
    }

    public async Task<string?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        await fileLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var map = cachedStore ?? await ReadStoreUnlockedAsync(cancellationToken).ConfigureAwait(false);
            cachedStore = map;
            if (!map.TryGetValue(key, out var base64Cipher))
            {
                return null;
            }

            var cipherBytes = Convert.FromBase64String(base64Cipher);
            var plainBytes = protector.Unprotect(cipherBytes);
            return Encoding.UTF8.GetString(plainBytes);
        }
        finally
        {
            fileLock.Release();
        }
    }

    public async Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        await fileLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var map = await ReadStoreUnlockedAsync(cancellationToken).ConfigureAwait(false);
            if (map.Remove(key))
            {
                await WriteStoreUnlockedAsync(map, cancellationToken).ConfigureAwait(false);
                cachedStore = map;
            }
        }
        finally
        {
            fileLock.Release();
        }
    }

    private async Task<Dictionary<string, string>> ReadStoreUnlockedAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(filePath))
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            var deserialized = await JsonSerializer.DeserializeAsync<Dictionary<string, string>>(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
            return deserialized is not null
                ? new Dictionary<string, string>(deserialized, StringComparer.Ordinal)
                : new Dictionary<string, string>(StringComparer.Ordinal);
        }
        catch (JsonException)
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }

    private async Task WriteStoreUnlockedAsync(Dictionary<string, string> store, CancellationToken cancellationToken)
    {
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tempPath = filePath + ".tmp";
        await using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            await JsonSerializer.SerializeAsync(stream, store, cancellationToken: cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        File.Move(tempPath, filePath, overwrite: true);
    }
}
