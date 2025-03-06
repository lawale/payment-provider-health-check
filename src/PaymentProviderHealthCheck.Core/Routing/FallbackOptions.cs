namespace PaymentProviderHealthCheck.Core.Routing;

public sealed class FallbackOptions
{
    public int MaxAttempts { get; init; } = 3;
    public bool RetryOnTimeout { get; init; } = true;
    public bool RetryOnServerError { get; init; } = true;
    public bool RetryOnRateLimit { get; init; }
}
