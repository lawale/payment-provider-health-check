using Microsoft.Extensions.DependencyInjection;
using PaymentProviderHealthCheck.Core;
using PaymentProviderHealthCheck.Core.CircuitBreaker;
using PaymentProviderHealthCheck.Core.Providers;
using PaymentProviderHealthCheck.Core.Routing;

namespace PaymentProviderHealthCheck.AspNetCore;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPaymentProviderHealthCheck(
        this IServiceCollection services,
        Action<HealthCheckConfiguration>? configure = null)
    {
        var config = new HealthCheckConfiguration();
        configure?.Invoke(config);

        services.AddSingleton(config.ScoringWeights);
        services.AddSingleton<IHealthMetricsStore, InMemoryHealthMetricsStore>();
        services.AddSingleton<ProviderRegistry>();
        services.AddSingleton<ProviderHealthScorer>(sp =>
            new ProviderHealthScorer(
                sp.GetRequiredService<IHealthMetricsStore>(),
                sp.GetRequiredService<ScoringWeights>(),
                config.MetricsWindow));

        // Register default routing strategy
        services.AddSingleton<IRoutingStrategy>(new PriorityStrategy());

        services.AddSingleton<PaymentRouter>(sp =>
            new PaymentRouter(
                sp.GetRequiredService<ProviderRegistry>(),
                sp.GetRequiredService<ProviderHealthScorer>(),
                sp.GetRequiredService<IRoutingStrategy>()));

        return services;
    }
}

public sealed class HealthCheckConfiguration
{
    public ScoringWeights ScoringWeights { get; set; } = new();
    public TimeSpan MetricsWindow { get; set; } = TimeSpan.FromMinutes(10);
    public CircuitBreakerOptions CircuitBreaker { get; set; } = new();
    public FallbackOptions Fallback { get; set; } = new();
}
