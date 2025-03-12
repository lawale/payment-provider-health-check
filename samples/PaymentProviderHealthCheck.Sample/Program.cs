using PaymentProviderHealthCheck.Core;
using PaymentProviderHealthCheck.Core.CircuitBreaker;
using PaymentProviderHealthCheck.Core.Providers;
using PaymentProviderHealthCheck.Core.Routing;

Console.WriteLine("=== PaymentProviderHealthCheck Sample ===");
Console.WriteLine();

// --- Step 1: Set up providers ---
Console.WriteLine("1. Registering providers...");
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

registry.Register(new ProviderRegistration
{
    ProviderId = "flutterwave",
    DisplayName = "Flutterwave",
    SupportedPaymentMethods = ["card", "bank_transfer", "mobile_money"],
    SupportedCurrencies = ["NGN", "GHS", "KES", "ZAR"],
    TransactionFeePercentage = 0.014m,
    TransactionFeeFlat = 0.00m,
    BasePriority = 1
});

Console.WriteLine($"   Registered {registry.GetAll().Count} providers");
Console.WriteLine();

// --- Step 2: Simulate traffic ---
Console.WriteLine("2. Simulating transaction traffic...");
var store = new InMemoryHealthMetricsStore();
var random = new Random(42);
var now = DateTimeOffset.UtcNow;

// Stripe: healthy (99% success, fast)
SimulateProvider(store, "stripe", now, count: 200, successRate: 0.995, avgLatencyMs: 250, random);

// Paystack: degraded (92% success, slower latency)
SimulateProvider(store, "paystack", now, count: 150, successRate: 0.92, avgLatencyMs: 1500, random);

// Flutterwave: unhealthy (75% success, high latency)
SimulateProvider(store, "flutterwave", now, count: 100, successRate: 0.75, avgLatencyMs: 4000, random);

Console.WriteLine("   Stripe:      200 transactions (99.5% success, ~250ms)");
Console.WriteLine("   Paystack:    150 transactions (92% success, ~1500ms)");
Console.WriteLine("   Flutterwave: 100 transactions (75% success, ~4000ms)");
Console.WriteLine();

// --- Step 3: Calculate health scores ---
Console.WriteLine("3. Calculating health scores...");
var scorer = new ProviderHealthScorer(store);

foreach (var provider in registry.GetAll())
{
    var score = scorer.CalculateScore(provider.ProviderId);
    Console.WriteLine($"   {provider.DisplayName,-15} Score: {score.OverallScore,5:F1} | Status: {score.Status,-10} | " +
        $"SuccessRate: {score.Metrics.SuccessRate:P1} | P95: {score.Metrics.P95Latency.TotalMilliseconds:F0}ms");
}
Console.WriteLine();

// --- Step 4: Demonstrate routing ---
Console.WriteLine("4. Routing decisions...");

var priorityRouter = new PaymentRouter(registry, scorer, new PriorityStrategy());
var weightedRouter = new PaymentRouter(registry, scorer, new WeightedHealthStrategy());

Console.WriteLine("   --- Priority Strategy (NGN card) ---");
var decision1 = priorityRouter.SelectProvider("card", "NGN");
Console.WriteLine($"   Selected: {decision1.SelectedProvider} (score: {decision1.ProviderScore:F1})");
Console.WriteLine($"   Reason: {decision1.Reason}");
Console.WriteLine();

Console.WriteLine("   --- Priority Strategy (USD card) ---");
var decision2 = priorityRouter.SelectProvider("card", "USD");
Console.WriteLine($"   Selected: {decision2.SelectedProvider} (score: {decision2.ProviderScore:F1})");
Console.WriteLine();

Console.WriteLine("   --- Weighted Strategy (NGN card, 10 attempts) ---");
var counts = new Dictionary<string, int>();
for (int i = 0; i < 10; i++)
{
    var d = weightedRouter.SelectProvider("card", "NGN");
    counts[d.SelectedProvider] = counts.GetValueOrDefault(d.SelectedProvider) + 1;
}
foreach (var (provider, count) in counts.OrderByDescending(kvp => kvp.Value))
    Console.WriteLine($"   {provider}: {count}/10 selections");
Console.WriteLine();

// --- Step 5: Demonstrate circuit breaker ---
Console.WriteLine("5. Circuit breaker demonstration...");

var cb = new PaymentCircuitBreaker("flutterwave", new CircuitBreakerOptions
{
    FailureThreshold = 3,
    OpenDuration = TimeSpan.FromMilliseconds(50),
    HalfOpenMaxAttempts = 2,
    RecoveryTrafficSteps = [25, 50, 100],
    RecoveryStepSuccessThreshold = 2
});

Console.WriteLine($"   Initial state: {cb.State} (traffic: {cb.TrafficPercentage}%)");

// Trigger failures
Console.WriteLine("   Recording 3 timeouts...");
cb.RecordFailure(ErrorCategory.Timeout);
cb.RecordFailure(ErrorCategory.Timeout);
cb.RecordFailure(ErrorCategory.Timeout);
Console.WriteLine($"   State: {cb.State} (traffic: {cb.TrafficPercentage}%)");

// Wait for open duration
Thread.Sleep(100);
cb.ShouldAllow(); // Triggers transition to HalfOpen
Console.WriteLine($"   After cooldown: {cb.State} (traffic: {cb.TrafficPercentage}%)");

// Succeed in half-open
cb.RecordSuccess(TimeSpan.FromMilliseconds(200));
cb.RecordSuccess(TimeSpan.FromMilliseconds(200));
Console.WriteLine($"   After 2 successes: {cb.State} (traffic: {cb.TrafficPercentage}%)");

// Progress through recovery
cb.RecordSuccess(TimeSpan.FromMilliseconds(200));
cb.RecordSuccess(TimeSpan.FromMilliseconds(200));
Console.WriteLine($"   Recovery step 1: {cb.State} (traffic: {cb.TrafficPercentage}%)");

cb.RecordSuccess(TimeSpan.FromMilliseconds(200));
cb.RecordSuccess(TimeSpan.FromMilliseconds(200));
Console.WriteLine($"   Recovery step 2: {cb.State} (traffic: {cb.TrafficPercentage}%)");

cb.RecordSuccess(TimeSpan.FromMilliseconds(200));
cb.RecordSuccess(TimeSpan.FromMilliseconds(200));
Console.WriteLine($"   Fully recovered: {cb.State} (traffic: {cb.TrafficPercentage}%)");
Console.WriteLine();

// --- Step 6: Demonstrate fallback chain ---
Console.WriteLine("6. Fallback chain...");
var routerWithCb = new PaymentRouter(registry, scorer, new PriorityStrategy());
var fallbacks = routerWithCb.GetFallbackChain("card", "NGN", new HashSet<string>());
Console.WriteLine($"   NGN card fallback order: {string.Join(" -> ", fallbacks)}");

var fallbacksExcluding = routerWithCb.GetFallbackChain("card", "NGN", new HashSet<string> { fallbacks[0] });
Console.WriteLine($"   After {fallbacks[0]} fails: {string.Join(" -> ", fallbacksExcluding)}");
Console.WriteLine();

Console.WriteLine("=== Done ===");

// --- Helper methods ---
static void SimulateProvider(
    InMemoryHealthMetricsStore store, string providerId,
    DateTimeOffset now, int count, double successRate, int avgLatencyMs, Random random)
{
    for (int i = 0; i < count; i++)
    {
        var success = random.NextDouble() < successRate;
        var latency = TimeSpan.FromMilliseconds(avgLatencyMs * (0.5 + random.NextDouble()));

        ErrorCategory? error = null;
        if (!success)
        {
            error = random.NextDouble() switch
            {
                < 0.4 => ErrorCategory.Timeout,
                < 0.7 => ErrorCategory.ServerError,
                < 0.85 => ErrorCategory.ConnectionRefused,
                _ => ErrorCategory.Declined
            };
        }

        store.Record(providerId, new TransactionOutcome
        {
            Success = success,
            Latency = latency,
            ErrorCategory = error,
            Timestamp = now.AddSeconds(-i * 3)
        });
    }
}
