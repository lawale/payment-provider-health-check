using PaymentProviderHealthCheck.Core;
using PaymentProviderHealthCheck.Core.CircuitBreaker;
using PaymentProviderHealthCheck.Core.Providers;
using PaymentProviderHealthCheck.Core.Routing;

namespace PaymentProviderHealthCheck.Core.Tests;

public sealed class RoutingTests
{
    [Fact]
    public void Priority_strategy_selects_highest_score()
    {
        var strategy = new PriorityStrategy();
        var candidates = new List<ProviderCandidate>
        {
            new() { ProviderId = "a", HealthScore = 70.0, CircuitState = CircuitState.Closed, Eligible = true },
            new() { ProviderId = "b", HealthScore = 95.0, CircuitState = CircuitState.Closed, Eligible = true },
            new() { ProviderId = "c", HealthScore = 60.0, CircuitState = CircuitState.Closed, Eligible = true }
        };

        strategy.SelectProvider(candidates).Should().Be("b");
    }

    [Fact]
    public void Priority_strategy_skips_ineligible()
    {
        var strategy = new PriorityStrategy();
        var candidates = new List<ProviderCandidate>
        {
            new() { ProviderId = "a", HealthScore = 95.0, CircuitState = CircuitState.Open, Eligible = false, IneligibleReason = "Circuit open" },
            new() { ProviderId = "b", HealthScore = 70.0, CircuitState = CircuitState.Closed, Eligible = true },
        };

        strategy.SelectProvider(candidates).Should().Be("b");
    }

    [Fact]
    public void Priority_strategy_returns_null_when_none_eligible()
    {
        var strategy = new PriorityStrategy();
        var candidates = new List<ProviderCandidate>
        {
            new() { ProviderId = "a", HealthScore = 95.0, CircuitState = CircuitState.Open, Eligible = false },
        };

        strategy.SelectProvider(candidates).Should().BeNull();
    }

    [Fact]
    public void Weighted_strategy_returns_provider()
    {
        var strategy = new WeightedHealthStrategy();
        var candidates = new List<ProviderCandidate>
        {
            new() { ProviderId = "a", HealthScore = 95.0, CircuitState = CircuitState.Closed, Eligible = true },
            new() { ProviderId = "b", HealthScore = 50.0, CircuitState = CircuitState.Closed, Eligible = true },
        };

        // Should return one of the eligible providers
        var selected = strategy.SelectProvider(candidates);
        selected.Should().BeOneOf("a", "b");
    }

    [Fact]
    public void Router_selects_from_eligible_providers()
    {
        var registry = new ProviderRegistry();
        registry.Register(new ProviderRegistration
        {
            ProviderId = "stripe",
            DisplayName = "Stripe",
            SupportedPaymentMethods = ["card"],
            SupportedCurrencies = ["USD", "GBP"]
        });
        registry.Register(new ProviderRegistration
        {
            ProviderId = "paystack",
            DisplayName = "Paystack",
            SupportedPaymentMethods = ["card", "bank_transfer"],
            SupportedCurrencies = ["NGN"]
        });

        var store = new InMemoryHealthMetricsStore();
        var now = DateTimeOffset.UtcNow;

        // Give stripe good health
        for (int i = 0; i < 50; i++)
        {
            store.Record("stripe", new TransactionOutcome
            {
                Success = true,
                Latency = TimeSpan.FromMilliseconds(200),
                Timestamp = now.AddSeconds(-i)
            });
        }

        var scorer = new ProviderHealthScorer(store);
        var router = new PaymentRouter(registry, scorer, new PriorityStrategy());

        var decision = router.SelectProvider("card", "USD");
        decision.SelectedProvider.Should().Be("stripe");
        decision.Candidates.Should().HaveCount(2);
    }

    [Fact]
    public void Router_excludes_providers_that_dont_support_currency()
    {
        var registry = new ProviderRegistry();
        registry.Register(new ProviderRegistration
        {
            ProviderId = "paystack",
            DisplayName = "Paystack",
            SupportedPaymentMethods = ["card"],
            SupportedCurrencies = ["NGN"]
        });

        var store = new InMemoryHealthMetricsStore();
        var scorer = new ProviderHealthScorer(store);
        var router = new PaymentRouter(registry, scorer, new PriorityStrategy());

        var decision = router.SelectProvider("card", "USD");
        // Paystack doesn't support USD, so should have no eligible provider
        var paystackCandidate = decision.Candidates.First(c => c.ProviderId == "paystack");
        paystackCandidate.Eligible.Should().BeFalse();
    }

    [Fact]
    public void Router_excludes_providers_with_open_circuit()
    {
        var registry = new ProviderRegistry();
        registry.Register(new ProviderRegistration
        {
            ProviderId = "stripe",
            DisplayName = "Stripe",
            SupportedPaymentMethods = ["card"],
            SupportedCurrencies = ["USD"]
        });

        var store = new InMemoryHealthMetricsStore();
        var scorer = new ProviderHealthScorer(store);

        // Create a tripped circuit breaker
        var cb = new PaymentCircuitBreaker("stripe", new CircuitBreakerOptions { FailureThreshold = 1 });
        cb.RecordFailure(ErrorCategory.Timeout);

        var router = new PaymentRouter(registry, scorer, new PriorityStrategy(), [cb]);

        var decision = router.SelectProvider("card", "USD");
        var stripeCandidate = decision.Candidates.First(c => c.ProviderId == "stripe");
        stripeCandidate.Eligible.Should().BeFalse();
        stripeCandidate.IneligibleReason.Should().Contain("Circuit breaker");
    }

    [Fact]
    public void Fallback_chain_excludes_tried_providers()
    {
        var registry = new ProviderRegistry();
        registry.Register(new ProviderRegistration
        {
            ProviderId = "stripe",
            DisplayName = "Stripe",
            SupportedPaymentMethods = ["card"],
            SupportedCurrencies = ["USD"]
        });
        registry.Register(new ProviderRegistration
        {
            ProviderId = "adyen",
            DisplayName = "Adyen",
            SupportedPaymentMethods = ["card"],
            SupportedCurrencies = ["USD"]
        });

        var store = new InMemoryHealthMetricsStore();
        var now = DateTimeOffset.UtcNow;
        for (int i = 0; i < 20; i++)
        {
            store.Record("adyen", new TransactionOutcome
            {
                Success = true, Latency = TimeSpan.FromMilliseconds(300), Timestamp = now.AddSeconds(-i)
            });
        }

        var scorer = new ProviderHealthScorer(store);
        var router = new PaymentRouter(registry, scorer, new PriorityStrategy());

        var fallbacks = router.GetFallbackChain("card", "USD", new HashSet<string> { "stripe" });
        fallbacks.Should().Contain("adyen");
        fallbacks.Should().NotContain("stripe");
    }
}
