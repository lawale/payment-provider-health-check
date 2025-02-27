namespace PaymentProviderHealthCheck.Core;

public sealed class ProviderHealthScorer
{
    private readonly IHealthMetricsStore _store;
    private readonly ScoringWeights _weights;
    private readonly TimeSpan _metricsWindow;

    public ProviderHealthScorer(
        IHealthMetricsStore store,
        ScoringWeights? weights = null,
        TimeSpan? metricsWindow = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _weights = weights ?? new ScoringWeights();
        _metricsWindow = metricsWindow ?? TimeSpan.FromMinutes(10);
    }

    public ProviderHealthScore CalculateScore(string providerId)
    {
        var metrics = _store.GetMetrics(providerId, _metricsWindow);

        if (metrics.TotalTransactions == 0)
        {
            return new ProviderHealthScore
            {
                ProviderId = providerId,
                OverallScore = 0.0,
                Status = HealthStatus.Unknown,
                SuccessRateScore = 0.0,
                LatencyScore = 0.0,
                ErrorRateScore = 0.0,
                AvailabilityScore = 0.0,
                Metrics = metrics,
                CalculatedAt = DateTimeOffset.UtcNow
            };
        }

        var successRateScore = ScoreSuccessRate(metrics.SuccessRate);
        var latencyScore = ScoreLatency(metrics.P95Latency);
        var errorRateScore = ScoreErrorRate(metrics);
        var availabilityScore = ScoreAvailability(metrics);

        var overallScore =
            (successRateScore * _weights.SuccessRate) +
            (latencyScore * _weights.Latency) +
            (errorRateScore * _weights.ErrorRate) +
            (availabilityScore * _weights.Availability);

        var status = overallScore switch
        {
            >= 80 => HealthStatus.Healthy,
            >= 50 => HealthStatus.Degraded,
            >= 20 => HealthStatus.Unhealthy,
            _ => HealthStatus.Down
        };

        return new ProviderHealthScore
        {
            ProviderId = providerId,
            OverallScore = overallScore,
            Status = status,
            SuccessRateScore = successRateScore,
            LatencyScore = latencyScore,
            ErrorRateScore = errorRateScore,
            AvailabilityScore = availabilityScore,
            Metrics = metrics,
            CalculatedAt = DateTimeOffset.UtcNow
        };
    }

    /// <summary>
    /// Success rate scoring (stepped):
    /// 100 if >= 99.5%, 80 if >= 98%, 60 if >= 95%, 40 if >= 90%, 20 if >= 80%, 0 otherwise
    /// </summary>
    internal static double ScoreSuccessRate(double successRate) => successRate switch
    {
        >= 0.995 => 100.0,
        >= 0.98 => 80.0,
        >= 0.95 => 60.0,
        >= 0.90 => 40.0,
        >= 0.80 => 20.0,
        _ => 0.0
    };

    /// <summary>
    /// P95 latency scoring (stepped):
    /// 100 if <= 500ms, 80 if <= 1s, 60 if <= 2s, 40 if <= 5s, 20 if <= 10s, 0 otherwise
    /// </summary>
    internal static double ScoreLatency(TimeSpan p95Latency) => p95Latency.TotalMilliseconds switch
    {
        <= 500 => 100.0,
        <= 1000 => 80.0,
        <= 2000 => 60.0,
        <= 5000 => 40.0,
        <= 10000 => 20.0,
        _ => 0.0
    };

    /// <summary>
    /// Error rate scoring:
    /// 100 if only Declined errors (not provider's fault)
    /// 80 if < 1% transient errors
    /// 40 if < 5% transient errors
    /// 0 if >= 5% transient errors or any auth errors
    /// </summary>
    internal static double ScoreErrorRate(HealthMetrics metrics)
    {
        if (metrics.TotalTransactions == 0) return 100.0;

        // Check for authentication errors (always score 0)
        if (metrics.ErrorsByCategory.ContainsKey(ErrorCategory.AuthenticationError))
            return 0.0;

        // Transient errors = Timeout + ConnectionRefused + ServerError + RateLimited
        var transientErrors = 0;
        foreach (var (category, count) in metrics.ErrorsByCategory)
        {
            if (category is ErrorCategory.Timeout or ErrorCategory.ConnectionRefused
                or ErrorCategory.ServerError or ErrorCategory.RateLimited)
            {
                transientErrors += count;
            }
        }

        var transientErrorRate = (double)transientErrors / metrics.TotalTransactions;

        if (transientErrors == 0) return 100.0;
        if (transientErrorRate < 0.01) return 80.0;
        if (transientErrorRate < 0.05) return 40.0;
        return 0.0;
    }

    /// <summary>
    /// Availability scoring based on whether there were any extended gaps with no transactions.
    /// Simplified: based on the proportion of errors that are connection-level failures.
    /// 100 if no connection failures, 80 if < 1%, 40 if < 5%, 0 if >= 5%
    /// </summary>
    internal static double ScoreAvailability(HealthMetrics metrics)
    {
        if (metrics.TotalTransactions == 0) return 100.0;

        var connectionFailures = 0;
        if (metrics.ErrorsByCategory.TryGetValue(ErrorCategory.ConnectionRefused, out var connCount))
            connectionFailures += connCount;
        if (metrics.ErrorsByCategory.TryGetValue(ErrorCategory.Timeout, out var timeoutCount))
            connectionFailures += timeoutCount;

        var failureRate = (double)connectionFailures / metrics.TotalTransactions;

        if (connectionFailures == 0) return 100.0;
        if (failureRate < 0.01) return 80.0;
        if (failureRate < 0.05) return 40.0;
        return 0.0;
    }
}
