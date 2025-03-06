using PaymentProviderHealthCheck.Core.Providers;

namespace PaymentProviderHealthCheck.Core.Routing;

public sealed class LowestCostStrategy : IRoutingStrategy
{
    private readonly ProviderRegistry _registry;
    private readonly double _minimumHealthScore;

    public LowestCostStrategy(ProviderRegistry registry, double minimumHealthScore = 50.0)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _minimumHealthScore = minimumHealthScore;
    }

    public string Name => "LowestCost";

    public string? SelectProvider(IReadOnlyList<ProviderCandidate> candidates)
    {
        var eligible = candidates.Where(c => c.Eligible && c.HealthScore >= _minimumHealthScore).ToList();
        if (eligible.Count == 0)
        {
            // Fall back to healthiest provider regardless of cost
            return candidates
                .Where(c => c.Eligible)
                .OrderByDescending(c => c.HealthScore)
                .FirstOrDefault()?.ProviderId;
        }

        // Pick the one with the lowest fee
        return eligible
            .OrderBy(c =>
            {
                var reg = _registry.GetProvider(c.ProviderId);
                return reg?.TransactionFeePercentage ?? decimal.MaxValue;
            })
            .First().ProviderId;
    }
}
