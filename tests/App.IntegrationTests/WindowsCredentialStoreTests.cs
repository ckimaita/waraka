using App.Platform.Security;

namespace App.IntegrationTests;

public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute() { if (!OperatingSystem.IsWindows()) Skip = "Requires Windows native credential storage."; }
}

public sealed class WindowsCredentialStoreTests
{
    [WindowsFact]
    public async Task NativeStoreRoundTripSurvivesNewAdapterAndRemovesOnlyItsOwnTestEntry()
    {
        var key = "test:" + Guid.NewGuid().ToString("N"); var store = new WindowsCredentialStore();
        try
        {
            await store.SetAsync(key, "test-secret");
            Assert.Equal("test-secret", await new WindowsCredentialStore().GetAsync(key));
            await store.SetAsync(key, "replacement"); Assert.Equal("replacement", await store.GetAsync(key));
            await store.RemoveAsync(key); Assert.Null(await store.GetAsync(key));
        }
        finally { await store.RemoveAsync(key); }
    }
    [WindowsFact]
    public async Task LegacySecretMovesOnlyAfterVerifiedNativeStorage()
    {
        var directory = Path.Combine(Path.GetTempPath(), "waraka-secret-migration-" + Guid.NewGuid().ToString("N"));
        var paths = new App.Platform.Paths.AppPaths(directory); var native = new App.Core.Security.InMemorySecretStore();
        try
        {
            var legacy = new EncryptedFileSecretStore(paths);
            await legacy.SetAsync("test-reference", "test-value");
            await LegacySecretMigration.MigrateAsync(paths, native);
            Assert.Equal("test-value", await native.GetAsync("test-reference"));
            Assert.Empty(await new EncryptedFileSecretStore(paths).GetReferencesAsync());
        }
        finally { Directory.Delete(directory, true); }
    }

}
