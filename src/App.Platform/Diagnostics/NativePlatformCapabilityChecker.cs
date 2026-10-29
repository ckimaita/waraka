using App.Core.Platform;
using App.Core.Security;

namespace App.Platform.Diagnostics;

public sealed class NativePlatformCapabilityChecker(ISecretStore secretStore) : IPlatformCapabilityChecker
{
    public async Task<PlatformCapabilities> CheckAsync(CancellationToken cancellationToken = default)
    {
        var secretStoreResult = await CheckSecretStoreAsync(cancellationToken);
        return new PlatformCapabilities(
            secretStoreResult.Available,
            secretStoreResult.Message,
            false,
            "WebView runtime availability is determined when the desktop view is initialized.");
    }

    private async Task<(bool Available, string Message)> CheckSecretStoreAsync(CancellationToken cancellationToken)
    {
        var probeKey = "platform-capability-probe:" + Guid.NewGuid().ToString("N");
        const string probeSecret = "available";
        try
        {
            await secretStore.SetAsync(probeKey, probeSecret, cancellationToken);
            var value = await secretStore.GetAsync(probeKey, cancellationToken);
            await secretStore.RemoveAsync(probeKey, cancellationToken);
            return value == probeSecret
                ? (true, "Native secret storage is ready.")
                : (false, "Native secret storage returned an unexpected value.");
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException or PlatformNotSupportedException or System.ComponentModel.Win32Exception)
        {
            return (false, "SecretStoreUnavailable");
        }
    }
}
