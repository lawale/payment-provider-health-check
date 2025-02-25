using System.Collections.Concurrent;

namespace PaymentProviderHealthCheck.Core;

public sealed class InMemoryHealthMetricsStore : IHealthMetricsStore
{
    private readonly ConcurrentDictionary<string, List<TransactionOutcome>> _outcomes = new();
    private readonly object _lock = new();

    public void Record(string providerId, TransactionOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(providerId);
        ArgumentNullException.ThrowIfNull(outcome);

        var list = _outcomes.GetOrAdd(providerId, _ => new List<TransactionOutcome>());
        lock (_lock)
        {
            list.Add(outcome);
        }
    }

    public IReadOnlyList<TransactionOutcome> GetRecentOutcomes(string providerId, TimeSpan window)
    {
        if (!_outcomes.TryGetValue(providerId, out var list))
            return Array.Empty<TransactionOutcome>();

        var cutoff = DateTimeOffset.UtcNow - window;
        lock (_lock)
        {
            return list.Where(o => o.Timestamp >= cutoff).ToList();
        }
    }

    public HealthMetrics GetMetrics(string providerId, TimeSpan window)
    {
        var outcomes = GetRecentOutcomes(providerId, window);
        var windowStart = DateTimeOffset.UtcNow - window;

        if (outcomes.Count == 0)
        {
            return new HealthMetrics
            {
                SuccessRate = 0.0,
                TotalTransactions = 0,
                SuccessfulTransactions = 0,
                FailedTransactions = 0,
                P50Latency = TimeSpan.Zero,
                P95Latency = TimeSpan.Zero,
                P99Latency = TimeSpan.Zero,
                MaxLatency = TimeSpan.Zero,
                ErrorsByCategory = new Dictionary<ErrorCategory, int>(),
                WindowDuration = window,
                WindowStart = windowStart
            };
        }

        var successes = outcomes.Count(o => o.Success);
        var failures = outcomes.Count - successes;
        var successRate = (double)successes / outcomes.Count;

        // Calculate latency percentiles from sorted latencies
        var sortedLatencies = outcomes
            .Select(o => o.Latency)
            .OrderBy(l => l)
            .ToList();

        var p50 = GetPercentile(sortedLatencies, 0.50);
        var p95 = GetPercentile(sortedLatencies, 0.95);
        var p99 = GetPercentile(sortedLatencies, 0.99);
        var max = sortedLatencies[^1];

        // Error breakdown - only count non-success outcomes that have an error category
        var errorsByCategory = outcomes
            .Where(o => !o.Success && o.ErrorCategory.HasValue)
            .GroupBy(o => o.ErrorCategory!.Value)
            .ToDictionary(g => g.Key, g => g.Count());

        return new HealthMetrics
        {
            SuccessRate = successRate,
            TotalTransactions = outcomes.Count,
            SuccessfulTransactions = successes,
            FailedTransactions = failures,
            P50Latency = p50,
            P95Latency = p95,
            P99Latency = p99,
            MaxLatency = max,
            ErrorsByCategory = errorsByCategory,
            WindowDuration = window,
            WindowStart = windowStart
        };
    }

    private static TimeSpan GetPercentile(List<TimeSpan> sorted, double percentile)
    {
        if (sorted.Count == 0) return TimeSpan.Zero;
        if (sorted.Count == 1) return sorted[0];

        var index = (int)Math.Ceiling(percentile * sorted.Count) - 1;
        return sorted[Math.Max(0, Math.Min(index, sorted.Count - 1))];
    }
}
