namespace PaymentProviderHealthCheck.Core;

public sealed class ProviderHealthScore
{
    public required string ProviderId { get; init; }
    public required double OverallScore { get; init; }
    public required HealthStatus Status { get; init; }
    public required double SuccessRateScore { get; init; }
    public required double LatencyScore { get; init; }
    public required double ErrorRateScore { get; init; }
    public required double AvailabilityScore { get; init; }
    public required HealthMetrics Metrics { get; init; }
    public required DateTimeOffset CalculatedAt { get; init; }

    public override string ToString() =>
        $"{ProviderId}: {OverallScore:F1} ({Status})";
}
