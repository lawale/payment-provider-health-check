namespace PaymentProviderHealthCheck.Core.CircuitBreaker;

public sealed class CircuitBreakerOptions
{
    public int FailureThreshold { get; init; } = 5;
    public TimeSpan FailureWindow { get; init; } = TimeSpan.FromMinutes(1);
    public TimeSpan OpenDuration { get; init; } = TimeSpan.FromSeconds(30);
    public TimeSpan MaxOpenDuration { get; init; } = TimeSpan.FromMinutes(5);
    public double OpenDurationMultiplier { get; init; } = 2.0;
    public int HalfOpenMaxAttempts { get; init; } = 3;
    public int[] RecoveryTrafficSteps { get; init; } = [10, 25, 50, 100];
    public TimeSpan RecoveryStepDuration { get; init; } = TimeSpan.FromSeconds(30);
    public int RecoveryStepSuccessThreshold { get; init; } = 5;
    public ErrorCategory[] FailureCategories { get; init; } =
    [
        ErrorCategory.Timeout,
        ErrorCategory.ConnectionRefused,
        ErrorCategory.ServerError
    ];
}
