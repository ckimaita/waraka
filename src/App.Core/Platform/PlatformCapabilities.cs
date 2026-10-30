namespace App.Core.Platform;

public sealed record PlatformCapabilities(
    bool SecretStoreAvailable,
    string SecretStoreMessage,
    bool WebViewRuntimeAvailable,
    string WebViewMessage);

public interface IPlatformCapabilityChecker
{
    Task<PlatformCapabilities> CheckAsync(CancellationToken cancellationToken = default);
}
