using PaymentProviderHealthCheck.Core.CircuitBreaker;

namespace PaymentProviderHealthCheck.Core.Routing;

public sealed class ProviderCandidate
{
    public required string ProviderId { get; init; }
    public required double HealthScore { get; init; }
    public required CircuitState CircuitState { get; init; }
    public required bool Eligible { get; init; }
    public string? IneligibleReason { get; init; }
}
