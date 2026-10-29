using App.Platform.Security;
using Xunit;

namespace App.IntegrationTests;

public sealed class EncryptedFileSecretStoreTests : IDisposable
{
    private readonly string testDir;
    private readonly string testFile;

    public EncryptedFileSecretStoreTests()
    {
        testDir = Path.Combine(Path.GetTempPath(), "mailtree_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(testDir);
        testFile = Path.Combine(testDir, "secrets.dat");
    }

    public void Dispose()
    {
        if (Directory.Exists(testDir))
        {
            try { Directory.Delete(testDir, recursive: true); } catch { /* ignore */ }
        }
    }

    [WindowsFact]
    public async Task SetAndGetAsync_StoresAndRetrievesSecret()
    {
        var store = new EncryptedFileSecretStore(testFile);

        await store.SetAsync("account:1:token", "super_secret_token_123");
        var retrieved = await store.GetAsync("account:1:token");

        Assert.Equal("super_secret_token_123", retrieved);
    }

    [WindowsFact]
    public async Task GetAsync_ReturnsNull_WhenKeyDoesNotExist()
    {
        var store = new EncryptedFileSecretStore(testFile);

        var result = await store.GetAsync("nonexistent:key");

        Assert.Null(result);
    }

    [WindowsFact]
    public async Task RemoveAsync_DeletesStoredSecret()
    {
        var store = new EncryptedFileSecretStore(testFile);

        await store.SetAsync("temp:key", "temporary_value");
        Assert.NotNull(await store.GetAsync("temp:key"));

        await store.RemoveAsync("temp:key");
        Assert.Null(await store.GetAsync("temp:key"));
    }

    [WindowsFact]
    public async Task FileDoesNotContainPlaintextSecret()
    {
        var store = new EncryptedFileSecretStore(testFile);
        const string secret = "sensitive_cleartext_password_456!";

        await store.SetAsync("account:test", secret);

        var rawFileContent = await File.ReadAllTextAsync(testFile);
        Assert.DoesNotContain(secret, rawFileContent);
    }

    [WindowsFact]
    public async Task Persistence_SurvivesNewInstance()
    {
        var store1 = new EncryptedFileSecretStore(testFile);
        await store1.SetAsync("persistent:key", "survives_reboot");

        var store2 = new EncryptedFileSecretStore(testFile);
        var result = await store2.GetAsync("persistent:key");

        Assert.Equal("survives_reboot", result);
    }

    [Fact]
    public void PortableProtectorFailsClosed()
    {
        Assert.Throws<PlatformNotSupportedException>(() => new PortableDataProtector().Protect([1, 2, 3]));
    }
}
