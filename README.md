# PaymentProviderHealthCheck.NET

Real-time health monitoring, circuit breaking, and intelligent routing for payment provider integrations. Implements the circuit breaker pattern with payment-specific semantics: provider health scoring based on success rates and latency percentiles, automatic failover with configurable routing strategies, and gradual recovery ramp.

Built as a companion to my payment engineering writing at [olawalelawal.dev](https://olawalelawal.dev).

## The Problem

Payment providers don't fail catastrophically -- they degrade. Latency creeps up, success rates drop, specific banks start failing. Most monitoring treats this as binary (up/down), but payment providers exist on a spectrum. This library provides the health scoring, circuit breaking, and intelligent routing you need to handle that spectrum.

## Packages

| Package | Description |
|---------|-------------|
| `PaymentProviderHealthCheck` (Core) | Health scorer, circuit breaker, routing strategies, in-memory metrics store |
| `PaymentProviderHealthCheck.AspNetCore` | DI extensions for ASP.NET Core integration |

## Quick Start

### Basic Health Scoring

```csharp
var store = new InMemoryHealthMetricsStore();

// Record transaction outcomes as they happen
store.Record("stripe", new TransactionOutcome
{
    Success = true,
    Latency = TimeSpan.FromMilliseconds(230),
    Timestamp = DateTimeOffset.UtcNow
});

store.Record("stripe", new TransactionOutcome
{
    Success = false,
    Latency = TimeSpan.FromMilliseconds(5000),
    ErrorCategory = ErrorCategory.Timeout,
    Timestamp = DateTimeOffset.UtcNow
});

// Calculate composite health score (0-100)
var scorer = new ProviderHealthScorer(store);
var score = scorer.CalculateScore("stripe");

Console.WriteLine($"Score: {score.OverallScore:F1} ({score.Status})");
Console.WriteLine($"Success Rate: {score.Metrics.SuccessRate:P1}");
Console.WriteLine($"P95 Latency: {score.Metrics.P95Latency.TotalMilliseconds}ms");
```

### Circuit Breaker

```csharp
var breaker = new PaymentCircuitBreaker("stripe", new CircuitBreakerOptions
{
    FailureThreshold = 5,              // 5 failures to trip
    OpenDuration = TimeSpan.FromSeconds(30),  // Initial cooldown
    HalfOpenMaxAttempts = 3,           // Probe attempts before recovering
    RecoveryTrafficSteps = [10, 25, 50, 100], // Gradual ramp
    RecoveryStepSuccessThreshold = 5   // Successes needed per step
});

// Check before sending traffic
if (breaker.ShouldAllow())
{
    try
    {
        // ... call provider ...
        breaker.RecordSuccess(latency);
    }
    catch (TimeoutException)
    {
        breaker.RecordFailure(ErrorCategory.Timeout);
    }
}

Console.WriteLine($"State: {breaker.State}, Traffic: {breaker.TrafficPercentage}%");
```

### Intelligent Routing

```csharp
var registry = new ProviderRegistry();
registry.Register(new ProviderRegistration
{
    ProviderId = "stripe",
    DisplayName = "Stripe",
    SupportedPaymentMethods = ["card"],
    SupportedCurrencies = ["USD", "GBP", "EUR"],
    TransactionFeePercentage = 0.029m,
    TransactionFeeFlat = 0.30m,
    BasePriority = 0
});

registry.Register(new ProviderRegistration
{
    ProviderId = "paystack",
    DisplayName = "Paystack",
    SupportedPaymentMethods = ["card", "bank_transfer"],
    SupportedCurrencies = ["NGN", "GHS", "ZAR"],
    TransactionFeePercentage = 0.015m,
    TransactionFeeFlat = 100.00m,
    BasePriority = 0
});

var router = new PaymentRouter(registry, scorer, new PriorityStrategy());
var decision = router.SelectProvider("card", "NGN");

Console.WriteLine($"Route to: {decision.SelectedProvider} (score: {decision.ProviderScore:F1})");
```

### ASP.NET Core Integration

```csharp
builder.Services.AddPaymentProviderHealthCheck(config =>
{
    config.MetricsWindow = TimeSpan.FromMinutes(15);
    config.ScoringWeights = new ScoringWeights
    {
        SuccessRate = 0.50,
        Latency = 0.20,
        ErrorRate = 0.20,
        Availability = 0.10
    };
});
```

## Health Scoring

0-100 composite score from four weighted dimensions:

| Dimension | Weight | Scoring |
|-----------|--------|---------|
| Success Rate | 40% | >=99.5%=100, >=98%=80, >=95%=60, >=90%=40, >=80%=20, <80%=0 |
| P95 Latency | 25% | <=500ms=100, <=1s=80, <=2s=60, <=5s=40, <=10s=20, >10s=0 |
| Error Rate | 20% | No transient errors=100, <1%=80, <5%=40, >=5% or auth errors=0 |
| Availability | 15% | No connection failures=100, <1%=80, <5%=40, >=5%=0 |

**Key design decision:** `Declined` transactions (insufficient funds, expired card) are NOT counted against provider health -- these are legitimate business outcomes, not provider failures.

## Circuit Breaker

Four states with payment-specific semantics:

```
Closed ──[failures >= threshold]──> Open
Open ──[cooldown elapsed]──> HalfOpen
HalfOpen ──[probe succeeds]──> Recovering
HalfOpen ──[probe fails]──> Open (with exponential backoff)
Recovering ──[step threshold met]──> next step (10% -> 25% -> 50% -> 100%)
Recovering ──[any failure]──> Open
```

| State | Traffic | Behavior |
|-------|---------|----------|
| **Closed** | 100% | Normal operation. Tracks failures in sliding window. |
| **Open** | 0% | No traffic. Exponential backoff on cooldown timer. |
| **HalfOpen** | Probe | Limited attempts to test recovery. |
| **Recovering** | 10% -> 25% -> 50% -> 100% | Gradual traffic ramp with success thresholds per step. |

Only infrastructure errors trip the breaker (`Timeout`, `ConnectionRefused`, `ServerError`). Business errors like `Declined` and `ValidationError` are ignored.

## Routing Strategies

| Strategy | Selection Method |
|----------|-----------------|
| **Priority** | Always picks the highest-scoring eligible provider |
| **WeightedHealth** | Probability proportional to health score |
| **RoundRobinWeighted** | Rotation weighted by health score |
| **LowestCost** | Cheapest provider above minimum health threshold |

All strategies filter by eligibility first (payment method + currency support, circuit breaker state).

## Provider Registry

Register providers with their capabilities for automatic eligibility filtering:

```csharp
registry.Register(new ProviderRegistration
{
    ProviderId = "stripe",
    DisplayName = "Stripe",
    SupportedPaymentMethods = ["card"],
    SupportedCurrencies = ["USD", "GBP", "EUR"],
    TransactionFeePercentage = 0.029m,
    TransactionFeeFlat = 0.30m,
    BasePriority = 0
});

registry.Register(new ProviderRegistration
{
    ProviderId = "paystack",
    DisplayName = "Paystack",
    SupportedPaymentMethods = ["card", "bank_transfer"],
    SupportedCurrencies = ["NGN", "GHS", "ZAR"],
    TransactionFeePercentage = 0.015m,
    TransactionFeeFlat = 100.00m,
    BasePriority = 0
});

// Only providers supporting "card" + "NGN" will be considered
var eligible = registry.GetEligible("card", "NGN");
```

## Configuration

### CircuitBreakerOptions

```csharp
new CircuitBreakerOptions
{
    FailureThreshold = 5,                          // Failures to trip
    FailureWindow = TimeSpan.FromMinutes(1),       // Sliding window for counting
    OpenDuration = TimeSpan.FromSeconds(30),        // Initial cooldown
    MaxOpenDuration = TimeSpan.FromMinutes(5),      // Backoff cap
    OpenDurationMultiplier = 2.0,                   // Exponential backoff factor
    HalfOpenMaxAttempts = 3,                        // Probes before recovering
    RecoveryTrafficSteps = [10, 25, 50, 100],      // Traffic ramp percentages
    RecoveryStepDuration = TimeSpan.FromSeconds(30),// Min time per step
    RecoveryStepSuccessThreshold = 5,               // Successes to advance
    FailureCategories = [                           // What counts as failure
        ErrorCategory.Timeout,
        ErrorCategory.ConnectionRefused,
        ErrorCategory.ServerError
    ]
}
```

### ScoringWeights

```csharp
new ScoringWeights
{
    SuccessRate = 0.40,   // 40% weight
    Latency = 0.25,       // 25% weight
    ErrorRate = 0.20,     // 20% weight
    Availability = 0.15   // 15% weight
}
```

### FallbackOptions

```csharp
new FallbackOptions
{
    MaxAttempts = 3,
    RetryOnTimeout = true,
    RetryOnServerError = true,
    RetryOnRateLimit = false
}
```

## Project Structure

```
PaymentProviderHealthCheck.sln
src/
  PaymentProviderHealthCheck.Core/
    CircuitBreaker/
      CircuitBreakerOptions.cs    # Breaker configuration
      CircuitState.cs             # Closed, Open, HalfOpen, Recovering
      PaymentCircuitBreaker.cs    # State machine with gradual recovery
    Providers/
      ProviderRegistration.cs     # Provider capabilities (methods, currencies, fees)
      ProviderRegistry.cs         # Registration + eligibility filtering
    Routing/
      IRoutingStrategy.cs         # Strategy interface
      PriorityStrategy.cs         # Highest score wins
      WeightedHealthStrategy.cs   # Probabilistic by score
      RoundRobinWeightedStrategy.cs  # Round-robin biased by score
      LowestCostStrategy.cs       # Cheapest above health threshold
      PaymentRouter.cs            # Orchestrates strategy + fallback chain
      FallbackOptions.cs          # Retry configuration
      ProviderCandidate.cs        # Candidate with score + eligibility
      RoutingResult.cs            # Decision + attempt history
    ErrorCategory.cs              # Timeout, ServerError, Declined, etc.
    HealthMetrics.cs              # Aggregated metrics snapshot
    HealthStatus.cs               # Healthy, Degraded, Unhealthy, Down
    IHealthMetricsStore.cs        # Storage abstraction
    InMemoryHealthMetricsStore.cs # Thread-safe in-memory implementation
    ProviderHealthScore.cs        # Composite score with breakdown
    ProviderHealthScorer.cs       # Scoring engine with stepped functions
    ScoringWeights.cs             # Configurable dimension weights
    TransactionOutcome.cs         # Individual transaction record
  PaymentProviderHealthCheck.AspNetCore/
    ServiceCollectionExtensions.cs  # AddPaymentProviderHealthCheck() DI
samples/
  PaymentProviderHealthCheck.Sample/
    Program.cs                    # Console app demonstrating all features
tests/
  PaymentProviderHealthCheck.Core.Tests/
    HealthScorerTests.cs
    CircuitBreakerTests.cs
```

## Building

```bash
dotnet build
dotnet test
dotnet run --project samples/PaymentProviderHealthCheck.Sample
dotnet pack
```

## Blog Context

This library implements patterns discussed on [olawalelawal.dev](https://olawalelawal.dev):

- **Timeout cascades** -- why simple retries make things worse
- **Intermediary chain failures** -- provider dependencies and cascade effects
- **Declined vs failed** -- distinguishing business outcomes from infrastructure failures

## License

MIT
