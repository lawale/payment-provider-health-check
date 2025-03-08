using PaymentProviderHealthCheck.Core;
using PaymentProviderHealthCheck.Core.CircuitBreaker;

namespace PaymentProviderHealthCheck.Core.Tests;

public sealed class CircuitBreakerTests
{
    [Fact]
    public void Initial_state_is_closed()
    {
        var cb = new PaymentCircuitBreaker("test-provider");
        cb.State.Should().Be(CircuitState.Closed);
        cb.TrafficPercentage.Should().Be(100);
    }

    [Fact]
    public void Closed_allows_all_traffic()
    {
        var cb = new PaymentCircuitBreaker("test-provider");
        cb.ShouldAllow().Should().BeTrue();
    }

    [Fact]
    public void Failures_below_threshold_stay_closed()
    {
        var cb = new PaymentCircuitBreaker("test-provider", new CircuitBreakerOptions
        {
            FailureThreshold = 5
        });

        for (int i = 0; i < 4; i++)
            cb.RecordFailure(ErrorCategory.Timeout);

        cb.State.Should().Be(CircuitState.Closed);
    }

    [Fact]
    public void Failures_at_threshold_trips_to_open()
    {
        var cb = new PaymentCircuitBreaker("test-provider", new CircuitBreakerOptions
        {
            FailureThreshold = 5
        });

        for (int i = 0; i < 5; i++)
            cb.RecordFailure(ErrorCategory.ServerError);

        cb.State.Should().Be(CircuitState.Open);
        cb.TrafficPercentage.Should().Be(0);
        cb.ShouldAllow().Should().BeFalse();
    }

    [Fact]
    public void Declined_errors_do_not_trip_breaker()
    {
        var cb = new PaymentCircuitBreaker("test-provider", new CircuitBreakerOptions
        {
            FailureThreshold = 3
        });

        for (int i = 0; i < 10; i++)
            cb.RecordFailure(ErrorCategory.Declined);

        cb.State.Should().Be(CircuitState.Closed);
    }

    [Fact]
    public void Open_transitions_to_halfopen_after_duration()
    {
        var cb = new PaymentCircuitBreaker("test-provider", new CircuitBreakerOptions
        {
            FailureThreshold = 1,
            OpenDuration = TimeSpan.FromMilliseconds(1) // Very short for testing
        });

        cb.RecordFailure(ErrorCategory.Timeout);
        cb.State.Should().Be(CircuitState.Open);

        Thread.Sleep(10); // Wait for open duration to expire

        // ShouldAllow triggers transition to HalfOpen
        cb.ShouldAllow().Should().BeTrue();
        cb.State.Should().Be(CircuitState.HalfOpen);
    }

    [Fact]
    public void HalfOpen_success_transitions_to_recovering()
    {
        var cb = new PaymentCircuitBreaker("test-provider", new CircuitBreakerOptions
        {
            FailureThreshold = 1,
            OpenDuration = TimeSpan.FromMilliseconds(1),
            HalfOpenMaxAttempts = 3
        });

        cb.RecordFailure(ErrorCategory.Timeout);
        Thread.Sleep(10);
        cb.ShouldAllow(); // Transitions to HalfOpen

        // Succeed enough times for half-open
        for (int i = 0; i < 3; i++)
            cb.RecordSuccess(TimeSpan.FromMilliseconds(100));

        cb.State.Should().Be(CircuitState.Recovering);
    }

    [Fact]
    public void HalfOpen_failure_returns_to_open()
    {
        var cb = new PaymentCircuitBreaker("test-provider", new CircuitBreakerOptions
        {
            FailureThreshold = 1,
            OpenDuration = TimeSpan.FromMilliseconds(1),
            HalfOpenMaxAttempts = 3
        });

        cb.RecordFailure(ErrorCategory.Timeout);
        Thread.Sleep(10);
        cb.ShouldAllow(); // Transitions to HalfOpen

        cb.RecordFailure(ErrorCategory.ServerError);
        cb.State.Should().Be(CircuitState.Open);
    }

    [Fact]
    public void Recovery_completes_back_to_closed()
    {
        var cb = new PaymentCircuitBreaker("test-provider", new CircuitBreakerOptions
        {
            FailureThreshold = 1,
            OpenDuration = TimeSpan.FromMilliseconds(1),
            HalfOpenMaxAttempts = 1,
            RecoveryTrafficSteps = [10, 100],
            RecoveryStepSuccessThreshold = 2
        });

        // Trip to open
        cb.RecordFailure(ErrorCategory.Timeout);
        Thread.Sleep(10);
        cb.ShouldAllow(); // -> HalfOpen

        // Pass half-open
        cb.RecordSuccess(TimeSpan.FromMilliseconds(100));
        cb.State.Should().Be(CircuitState.Recovering);

        // Pass first recovery step (10%)
        cb.RecordSuccess(TimeSpan.FromMilliseconds(100));
        cb.RecordSuccess(TimeSpan.FromMilliseconds(100));
        cb.State.Should().Be(CircuitState.Recovering); // Now at step 1 (100%)

        // Pass second recovery step (100%)
        cb.RecordSuccess(TimeSpan.FromMilliseconds(100));
        cb.RecordSuccess(TimeSpan.FromMilliseconds(100));
        cb.State.Should().Be(CircuitState.Closed);
    }

    [Fact]
    public void Recovery_failure_returns_to_open()
    {
        var cb = new PaymentCircuitBreaker("test-provider", new CircuitBreakerOptions
        {
            FailureThreshold = 1,
            OpenDuration = TimeSpan.FromMilliseconds(1),
            HalfOpenMaxAttempts = 1,
            RecoveryTrafficSteps = [10, 50, 100],
            RecoveryStepSuccessThreshold = 1
        });

        cb.RecordFailure(ErrorCategory.Timeout);
        Thread.Sleep(10);
        cb.ShouldAllow();
        cb.RecordSuccess(TimeSpan.FromMilliseconds(100)); // -> Recovering

        // Advance one step
        cb.RecordSuccess(TimeSpan.FromMilliseconds(100));

        // Fail during recovery
        cb.RecordFailure(ErrorCategory.ServerError);
        cb.State.Should().Be(CircuitState.Open);
    }
}
