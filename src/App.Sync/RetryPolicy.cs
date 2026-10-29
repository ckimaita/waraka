using App.Core.Providers;

namespace App.Sync;

public sealed class RetryPolicy
{
    public RetryPolicy(int maxAttempts = 5, TimeSpan? baseDelay = null, TimeSpan? maxDelay = null, Random? random = null)
    {
        MaxAttempts = maxAttempts;
        BaseDelay = baseDelay ?? TimeSpan.FromSeconds(2);
        MaxDelay = maxDelay ?? TimeSpan.FromMinutes(5);
        randomSource = random ?? Random.Shared;
    }

    public int MaxAttempts { get; }
    public TimeSpan BaseDelay { get; }
    public TimeSpan MaxDelay { get; }
    private Random randomSource { get; }

    public RetryDecision Decide(Exception exception, int attempt)
    {
        var retryable = exception is not ProviderException providerException || providerException.Kind is ProviderErrorKind.Network or ProviderErrorKind.RateLimited or ProviderErrorKind.Server;
        if (!retryable || attempt >= MaxAttempts)
        {
            return new RetryDecision(false, TimeSpan.Zero, attempt);
        }

        var exponential = Math.Min(MaxDelay.TotalMilliseconds, BaseDelay.TotalMilliseconds * Math.Pow(2, Math.Max(0, attempt - 1)));
        var jitter = exponential * (randomSource.NextDouble() * 0.25);
        return new RetryDecision(true, TimeSpan.FromMilliseconds(Math.Min(MaxDelay.TotalMilliseconds, exponential + jitter)), attempt);
    }
}

public sealed class ProviderErrorClassifier : IProviderErrorClassifier
{
    public ProviderErrorKind Classify(Exception exception) => exception switch
    {
        ProviderException providerException => providerException.Kind,
        OperationCanceledException => ProviderErrorKind.Network,
        IOException => ProviderErrorKind.Network,
        System.Net.Sockets.SocketException => ProviderErrorKind.Network,
        TimeoutException => ProviderErrorKind.Network,
        _ => ProviderErrorKind.Unknown,
    };
}
