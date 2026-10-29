using App.Core.Providers;
using App.Sync;

namespace App.Sync.Tests;

public class SyncInfrastructureTests
{
    [Fact]
    public void RetryPolicyDoesNotRetryAuthenticationFailures()
    {
        var policy = new RetryPolicy();
        var decision = policy.Decide(new ProviderException(ProviderErrorKind.Authentication, "expired"), 1);
        Assert.False(decision.ShouldRetry);
    }

    [Fact]
    public void RetryPolicyRetriesNetworkFailuresWithBoundedDelay()
    {
        var policy = new RetryPolicy(maxAttempts: 3, baseDelay: TimeSpan.FromMilliseconds(10), maxDelay: TimeSpan.FromMilliseconds(20), random: new Random(1));
        var decision = policy.Decide(new ProviderException(ProviderErrorKind.Network, "offline"), 1);
        Assert.True(decision.ShouldRetry);
        Assert.InRange(decision.Delay, TimeSpan.Zero, TimeSpan.FromMilliseconds(20));
    }

    [Fact]
    public void ProviderCapabilitiesReportSupportedFlags()
    {
        var capabilities = new ProviderCapabilities(ProviderCapability.Idle | ProviderCapability.Labels);
        Assert.True(capabilities.Supports(ProviderCapability.Idle));
        Assert.False(capabilities.Supports(ProviderCapability.FreeBusy));
    }
}
