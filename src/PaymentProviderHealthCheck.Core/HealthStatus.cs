namespace PaymentProviderHealthCheck.Core;

public enum HealthStatus
{
    Healthy,
    Degraded,
    Unhealthy,
    Down,
    Unknown
}
