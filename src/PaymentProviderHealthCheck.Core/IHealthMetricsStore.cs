namespace PaymentProviderHealthCheck.Core;

public interface IHealthMetricsStore
{
    void Record(string providerId, TransactionOutcome outcome);
    HealthMetrics GetMetrics(string providerId, TimeSpan window);
    IReadOnlyList<TransactionOutcome> GetRecentOutcomes(string providerId, TimeSpan window);
}
