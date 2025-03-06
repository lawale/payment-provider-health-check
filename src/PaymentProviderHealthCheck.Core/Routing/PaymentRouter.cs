using PaymentProviderHealthCheck.Core.CircuitBreaker;
using PaymentProviderHealthCheck.Core.Providers;

namespace PaymentProviderHealthCheck.Core.Routing;

public sealed class PaymentRouter
{
    private readonly ProviderRegistry _registry;
    private readonly ProviderHealthScorer _scorer;
    private readonly Dictionary<string, PaymentCircuitBreaker> _circuitBreakers;
    private readonly IRoutingStrategy _strategy;

    public PaymentRouter(
        ProviderRegistry registry,
        ProviderHealthScorer scorer,
        IRoutingStrategy strategy,
        IEnumerable<PaymentCircuitBreaker>? circuitBreakers = null)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _scorer = scorer ?? throw new ArgumentNullException(nameof(scorer));
        _strategy = strategy ?? throw new ArgumentNullException(nameof(strategy));
        _circuitBreakers = (circuitBreakers ?? Enumerable.Empty<PaymentCircuitBreaker>())
            .ToDictionary(cb => cb.ProviderId, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Select the best provider for a payment based on health scores, circuit breaker state,
    /// and routing strategy. Returns a routing decision (does not execute the payment).
    /// </summary>
    public RoutingDecision SelectProvider(string paymentMethod, string currency)
    {
        var providers = _registry.GetEligible(paymentMethod, currency);
        var candidates = new List<ProviderCandidate>();

        foreach (var provider in _registry.GetAll())
        {
            var score = _scorer.CalculateScore(provider.ProviderId);
            var breaker = _circuitBreakers.GetValueOrDefault(provider.ProviderId);
            var circuitState = breaker?.State ?? CircuitState.Closed;
            var allowed = breaker?.ShouldAllow() ?? true;

            var isEligible = providers.Any(p => p.ProviderId == provider.ProviderId) && allowed;
            string? ineligibleReason = null;

            if (!providers.Any(p => p.ProviderId == provider.ProviderId))
                ineligibleReason = $"Does not support {paymentMethod}/{currency}";
            else if (!allowed)
                ineligibleReason = $"Circuit breaker {circuitState}";

            candidates.Add(new ProviderCandidate
            {
                ProviderId = provider.ProviderId,
                HealthScore = score.OverallScore,
                CircuitState = circuitState,
                Eligible = isEligible,
                IneligibleReason = ineligibleReason
            });
        }

        var selectedId = _strategy.SelectProvider(candidates);

        var selectedCandidate = candidates.FirstOrDefault(c => c.ProviderId == selectedId);

        return new RoutingDecision
        {
            SelectedProvider = selectedId ?? "none",
            ProviderScore = selectedCandidate?.HealthScore ?? 0.0,
            Strategy = _strategy.Name,
            Reason = selectedCandidate is not null
                ? $"Selected by {_strategy.Name} strategy (score: {selectedCandidate.HealthScore:F1})"
                : "No eligible providers available",
            Candidates = candidates
        };
    }

    /// <summary>
    /// Gets the ordered fallback chain for a payment type, excluding already-tried providers.
    /// </summary>
    public IReadOnlyList<string> GetFallbackChain(string paymentMethod, string currency, HashSet<string> excludedProviders)
    {
        var providers = _registry.GetEligible(paymentMethod, currency);

        return providers
            .Where(p => !excludedProviders.Contains(p.ProviderId))
            .Select(p => new
            {
                p.ProviderId,
                Score = _scorer.CalculateScore(p.ProviderId).OverallScore,
                Allowed = _circuitBreakers.GetValueOrDefault(p.ProviderId)?.ShouldAllow() ?? true
            })
            .Where(p => p.Allowed)
            .OrderByDescending(p => p.Score)
            .Select(p => p.ProviderId)
            .ToList();
    }
}
