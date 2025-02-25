namespace PaymentProviderHealthCheck.Core;

public enum ErrorCategory
{
    Timeout,
    ConnectionRefused,
    RateLimited,
    ServerError,
    AuthenticationError,
    ValidationError,
    Declined,
    Unknown
}
