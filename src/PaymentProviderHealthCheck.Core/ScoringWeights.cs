namespace PaymentProviderHealthCheck.Core;

public sealed class ScoringWeights
{
    public double SuccessRate { get; init; } = 0.40;
    public double Latency { get; init; } = 0.25;
    public double ErrorRate { get; init; } = 0.20;
    public double Availability { get; init; } = 0.15;
}
