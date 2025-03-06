namespace PaymentProviderHealthCheck.Core.Routing;

public interface IRoutingStrategy
{
    string Name { get; }
    string? SelectProvider(IReadOnlyList<ProviderCandidate> candidates);
}
