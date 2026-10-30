using App.Core.Platform;
using App.Core.Security;
using App.Platform.Diagnostics;

namespace App.IntegrationTests;

public sealed class PlatformCapabilityCheckerTests
{
    [Fact]
    public async Task ReportsSecretStoreAvailabilityWithoutExposingSecret()
    {
        var checker = new NativePlatformCapabilityChecker(new FakeSecretStore());

        var capabilities = await checker.CheckAsync();

        Assert.True(capabilities.SecretStoreAvailable);
        Assert.DoesNotContain("available", capabilities.SecretStoreMessage, StringComparison.OrdinalIgnoreCase);
        Assert.False(capabilities.WebViewRuntimeAvailable);
    }

    private sealed class FakeSecretStore : ISecretStore
    {
        private string? value;

        public Task SetAsync(string key, string secret, CancellationToken cancellationToken = default)
        {
            value = secret;
            return Task.CompletedTask;
        }

        public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult(value);

        public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
        {
            value = null;
            return Task.CompletedTask;
        }
    }
}
