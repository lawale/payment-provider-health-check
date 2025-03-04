namespace PaymentProviderHealthCheck.Core.CircuitBreaker;

public enum CircuitState
{
    Closed,
    Open,
    HalfOpen,
    Recovering
}
