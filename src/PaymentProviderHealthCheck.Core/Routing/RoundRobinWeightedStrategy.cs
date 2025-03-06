namespace PaymentProviderHealthCheck.Core.Routing;

public sealed class RoundRobinWeightedStrategy : IRoutingStrategy
{
    private int _counter;

    public string Name => "RoundRobinWeighted";

    public string? SelectProvider(IReadOnlyList<ProviderCandidate> candidates)
    {
        var eligible = candidates.Where(c => c.Eligible).ToList();
        if (eligible.Count == 0) return null;
        if (eligible.Count == 1) return eligible[0].ProviderId;

        // Sort by health score descending so healthier providers come first
        var sorted = eligible.OrderByDescending(c => c.HealthScore).ToList();

        var index = Interlocked.Increment(ref _counter) % sorted.Count;
        return sorted[index].ProviderId;
    }
}
