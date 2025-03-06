namespace PaymentProviderHealthCheck.Core.Routing;

public sealed class PriorityStrategy : IRoutingStrategy
{
    public string Name => "Priority";

    public string? SelectProvider(IReadOnlyList<ProviderCandidate> candidates)
    {
        var best = candidates
            .Where(c => c.Eligible)
            .OrderByDescending(c => c.HealthScore)
            .FirstOrDefault();

        return best?.ProviderId;
    }
}
