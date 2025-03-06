namespace PaymentProviderHealthCheck.Core.Routing;

public sealed class WeightedHealthStrategy : IRoutingStrategy
{
    private readonly Random _random = new();

    public string Name => "WeightedHealth";

    public string? SelectProvider(IReadOnlyList<ProviderCandidate> candidates)
    {
        var eligible = candidates.Where(c => c.Eligible).ToList();
        if (eligible.Count == 0) return null;
        if (eligible.Count == 1) return eligible[0].ProviderId;

        var totalWeight = eligible.Sum(c => c.HealthScore);
        if (totalWeight <= 0) return eligible[0].ProviderId;

        var roll = _random.NextDouble() * totalWeight;
        var cumulative = 0.0;

        foreach (var candidate in eligible)
        {
            cumulative += candidate.HealthScore;
            if (roll <= cumulative)
                return candidate.ProviderId;
        }

        return eligible[^1].ProviderId;
    }
}
