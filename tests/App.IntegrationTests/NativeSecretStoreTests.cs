using App.Platform.Security;

namespace App.IntegrationTests;

public sealed class NativeSecretsFactAttribute : FactAttribute
{
    public NativeSecretsFactAttribute()
    {
        if (OperatingSystem.IsLinux() && Environment.GetEnvironmentVariable("WARAKA_NATIVE_SECRETS") != "1") Skip = "Requires the isolated CI Secret Service session.";
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux()) Skip = "Unsupported operating system.";
    }
}
public sealed class UnavailableSecretsFactAttribute : FactAttribute
{
    public UnavailableSecretsFactAttribute() { if (!OperatingSystem.IsLinux() || Environment.GetEnvironmentVariable("WARAKA_SECRET_STORE_UNAVAILABLE") != "1") Skip = "Requires a Linux process with an unavailable Secret Service bus."; }
}
public sealed class NativeSecretStoreTests
{
    [NativeSecretsFact]
    public async Task CurrentPlatformStoreUpdatesAcrossAdaptersAndDeletesOnlyProbeEntry()
    {
        var store = NativeSecretStore.Create(); var key = "waraka-ci:" + Guid.NewGuid().ToString("N");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try
        {
            await store.SetAsync(key, "test-密碼", timeout.Token);
            Assert.Equal("test-密碼", await NativeSecretStore.Create().GetAsync(key, timeout.Token));
            await store.SetAsync(key, "updated", timeout.Token); Assert.Equal("updated", await store.GetAsync(key, timeout.Token));
            await store.RemoveAsync(key, timeout.Token); Assert.Null(await store.GetAsync(key, timeout.Token));
        }
        finally { using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(5)); await store.RemoveAsync(key, cleanup.Token); }
    }
    [UnavailableSecretsFact]
    public async Task MissingLinuxServiceFailsClosed()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        await Assert.ThrowsAnyAsync<Exception>(() => new LinuxSecretServiceStore().SetAsync("unavailable-probe:" + Guid.NewGuid().ToString("N"), "test-value", timeout.Token));
    }
}
