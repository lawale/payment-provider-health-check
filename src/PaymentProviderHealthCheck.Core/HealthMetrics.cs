namespace PaymentProviderHealthCheck.Core;

public sealed class HealthMetrics
{
    public required double SuccessRate { get; init; }
    public required int TotalTransactions { get; init; }
    public required int SuccessfulTransactions { get; init; }
    public required int FailedTransactions { get; init; }
    public required TimeSpan P50Latency { get; init; }
    public required TimeSpan P95Latency { get; init; }
    public required TimeSpan P99Latency { get; init; }
    public required TimeSpan MaxLatency { get; init; }
    public required Dictionary<ErrorCategory, int> ErrorsByCategory { get; init; }
    public required TimeSpan WindowDuration { get; init; }
    public required DateTimeOffset WindowStart { get; init; }
}
