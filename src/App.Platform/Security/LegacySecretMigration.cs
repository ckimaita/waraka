using App.Core.Security;
using App.Platform.Paths;

namespace App.Platform.Security;

public static class LegacySecretMigration
{
    // No runtime fallback to the legacy file: remove a legacy entry only after verified native storage.
    public static async Task MigrateAsync(IAppPaths paths, ISecretStore native, CancellationToken token = default)
    {
        if (!OperatingSystem.IsWindows() || !File.Exists(paths.SecretsFile)) return;
        var legacy = new EncryptedFileSecretStore(paths, new DpapiDataProtector());
        foreach (var reference in await legacy.GetReferencesAsync(token))
        {
            var value = await legacy.GetAsync(reference, token);
            if (value is null) continue;
            if (await native.GetAsync(reference, token) is null) await native.SetAsync(reference, value, token);
            if (await native.GetAsync(reference, token) == value) await legacy.RemoveAsync(reference, token);
        }
    }
}
