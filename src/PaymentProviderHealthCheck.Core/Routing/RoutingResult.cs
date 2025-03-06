namespace PaymentProviderHealthCheck.Core.Routing;

public sealed class RoutingResult
{
    public required bool Success { get; init; }
    public required string ProviderId { get; init; }
    public string? ErrorMessage { get; init; }
    public required int ProvidersAttempted { get; init; }
    public required List<RoutingAttempt> Attempts { get; init; }
    public required TimeSpan TotalLatency { get; init; }
    public RoutingDecision? Decision { get; init; }
}

public sealed class RoutingDecision
{
    public required string SelectedProvider { get; init; }
    public required double ProviderScore { get; init; }
    public required string Strategy { get; init; }
    public required string Reason { get; init; }
    public required List<ProviderCandidate> Candidates { get; init; }
}

public sealed class RoutingAttempt
{
    public required string ProviderId { get; init; }
    public required bool Success { get; init; }
    public required TimeSpan Latency { get; init; }
    public string? ErrorMessage { get; init; }
    public ErrorCategory? ErrorCategory { get; init; }
}
