using PaymentProviderHealthCheck.Core;

namespace PaymentProviderHealthCheck.Core.Tests;

public sealed class HealthScorerTests
{
    // --- SuccessRate scoring ---
    [Theory]
    [InlineData(1.00, 100.0)]
    [InlineData(0.995, 100.0)]
    [InlineData(0.99, 80.0)]
    [InlineData(0.98, 80.0)]
    [InlineData(0.96, 60.0)]
    [InlineData(0.95, 60.0)]
    [InlineData(0.92, 40.0)]
    [InlineData(0.90, 40.0)]
    [InlineData(0.85, 20.0)]
    [InlineData(0.80, 20.0)]
    [InlineData(0.79, 0.0)]
    [InlineData(0.50, 0.0)]
    public void SuccessRate_scored_correctly(double rate, double expected) =>
        ProviderHealthScorer.ScoreSuccessRate(rate).Should().Be(expected);

    // --- Latency scoring ---
    [Theory]
    [InlineData(200, 100.0)]
    [InlineData(500, 100.0)]
    [InlineData(800, 80.0)]
    [InlineData(1000, 80.0)]
    [InlineData(1500, 60.0)]
    [InlineData(2000, 60.0)]
    [InlineData(3000, 40.0)]
    [InlineData(5000, 40.0)]
    [InlineData(7000, 20.0)]
    [InlineData(10000, 20.0)]
    [InlineData(15000, 0.0)]
    public void Latency_scored_correctly(int ms, double expected) =>
        ProviderHealthScorer.ScoreLatency(TimeSpan.FromMilliseconds(ms)).Should().Be(expected);

    // --- ErrorRate scoring ---
    [Fact]
    public void No_errors_scores_100()
    {
        var metrics = BuildMetrics(total: 100, successes: 100, errors: new());
        ProviderHealthScorer.ScoreErrorRate(metrics).Should().Be(100.0);
    }

    [Fact]
    public void Only_declined_errors_scores_100()
    {
        var metrics = BuildMetrics(total: 100, successes: 95,
            errors: new() { [ErrorCategory.Declined] = 5 });
        // Declined is not a transient error
        ProviderHealthScorer.ScoreErrorRate(metrics).Should().Be(100.0);
    }

    [Fact]
    public void Auth_error_scores_0()
    {
        var metrics = BuildMetrics(total: 100, successes: 99,
            errors: new() { [ErrorCategory.AuthenticationError] = 1 });
        ProviderHealthScorer.ScoreErrorRate(metrics).Should().Be(0.0);
    }

    [Fact]
    public void Less_than_1_percent_transient_scores_80()
    {
        // 200 total, 0.5% timeout error -> 80
        var metrics = BuildMetrics(total: 200, successes: 199,
            errors: new() { [ErrorCategory.Timeout] = 1 });
        ProviderHealthScorer.ScoreErrorRate(metrics).Should().Be(80.0);
    }

    [Fact]
    public void Less_than_5_percent_transient_scores_40()
    {
        // 100 total, 3% server errors -> 40
        var metrics = BuildMetrics(total: 100, successes: 97,
            errors: new() { [ErrorCategory.ServerError] = 3 });
        ProviderHealthScorer.ScoreErrorRate(metrics).Should().Be(40.0);
    }

    [Fact]
    public void Over_5_percent_transient_scores_0()
    {
        var metrics = BuildMetrics(total: 100, successes: 90,
            errors: new() { [ErrorCategory.Timeout] = 10 });
        ProviderHealthScorer.ScoreErrorRate(metrics).Should().Be(0.0);
    }

    // --- Full scoring integration ---
    [Fact]
    public void Perfect_provider_scores_100()
    {
        var store = new InMemoryHealthMetricsStore();
        var now = DateTimeOffset.UtcNow;

        for (int i = 0; i < 100; i++)
        {
            store.Record("stripe", new TransactionOutcome
            {
                Success = true,
                Latency = TimeSpan.FromMilliseconds(200),
                Timestamp = now.AddSeconds(-i)
            });
        }

        var scorer = new ProviderHealthScorer(store);
        var score = scorer.CalculateScore("stripe");

        score.OverallScore.Should().Be(100.0);
        score.Status.Should().Be(HealthStatus.Healthy);
    }

    [Fact]
    public void Unknown_provider_scores_0_with_unknown_status()
    {
        var store = new InMemoryHealthMetricsStore();
        var scorer = new ProviderHealthScorer(store);
        var score = scorer.CalculateScore("nonexistent");

        score.OverallScore.Should().Be(0.0);
        score.Status.Should().Be(HealthStatus.Unknown);
    }

    [Fact]
    public void Declined_transactions_do_not_affect_health_score()
    {
        var store = new InMemoryHealthMetricsStore();
        var now = DateTimeOffset.UtcNow;

        // 90 successes, 10 declined (should not count against health)
        for (int i = 0; i < 90; i++)
        {
            store.Record("paystack", new TransactionOutcome
            {
                Success = true,
                Latency = TimeSpan.FromMilliseconds(300),
                Timestamp = now.AddSeconds(-i)
            });
        }

        for (int i = 0; i < 10; i++)
        {
            store.Record("paystack", new TransactionOutcome
            {
                Success = false,
                Latency = TimeSpan.FromMilliseconds(100),
                ErrorCategory = ErrorCategory.Declined,
                Timestamp = now.AddSeconds(-90 - i)
            });
        }

        var scorer = new ProviderHealthScorer(store);
        var score = scorer.CalculateScore("paystack");

        // Success rate = 90/100 = 90%, but error rate should be 100 because only Declined errors
        score.ErrorRateScore.Should().Be(100.0);
    }

    private static HealthMetrics BuildMetrics(
        int total, int successes,
        Dictionary<ErrorCategory, int> errors) =>
        new()
        {
            SuccessRate = total > 0 ? (double)successes / total : 0.0,
            TotalTransactions = total,
            SuccessfulTransactions = successes,
            FailedTransactions = total - successes,
            P50Latency = TimeSpan.FromMilliseconds(200),
            P95Latency = TimeSpan.FromMilliseconds(400),
            P99Latency = TimeSpan.FromMilliseconds(800),
            MaxLatency = TimeSpan.FromMilliseconds(1000),
            ErrorsByCategory = errors,
            WindowDuration = TimeSpan.FromMinutes(10),
            WindowStart = DateTimeOffset.UtcNow.AddMinutes(-10)
        };
}
