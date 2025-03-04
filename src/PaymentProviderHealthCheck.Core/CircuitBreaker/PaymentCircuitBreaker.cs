namespace PaymentProviderHealthCheck.Core.CircuitBreaker;

public sealed class PaymentCircuitBreaker
{
    private readonly CircuitBreakerOptions _options;
    private readonly object _lock = new();
    private readonly List<DateTimeOffset> _recentFailures = new();
    private readonly Random _random = new();

    private CircuitState _state = CircuitState.Closed;
    private DateTimeOffset _openedAt;
    private TimeSpan _currentOpenDuration;
    private int _halfOpenSuccesses;
    private int _halfOpenAttempts;
    private int _recoveryStepIndex;
    private int _recoveryStepSuccesses;
    private DateTimeOffset _recoveryStepStartedAt;

    public string ProviderId { get; }

    public PaymentCircuitBreaker(string providerId, CircuitBreakerOptions? options = null)
    {
        ProviderId = providerId ?? throw new ArgumentNullException(nameof(providerId));
        _options = options ?? new CircuitBreakerOptions();
        _currentOpenDuration = _options.OpenDuration;
    }

    public CircuitState State
    {
        get { lock (_lock) { return _state; } }
    }

    public int TrafficPercentage
    {
        get
        {
            lock (_lock)
            {
                return _state switch
                {
                    CircuitState.Closed => 100,
                    CircuitState.Open => 0,
                    CircuitState.HalfOpen => 10, // minimal traffic for probing
                    CircuitState.Recovering => _recoveryStepIndex < _options.RecoveryTrafficSteps.Length
                        ? _options.RecoveryTrafficSteps[_recoveryStepIndex]
                        : 100,
                    _ => 0
                };
            }
        }
    }

    public bool ShouldAllow()
    {
        lock (_lock)
        {
            switch (_state)
            {
                case CircuitState.Closed:
                    return true;

                case CircuitState.Open:
                    if (DateTimeOffset.UtcNow - _openedAt >= _currentOpenDuration)
                    {
                        TransitionTo(CircuitState.HalfOpen);
                        return true; // Allow the first probe
                    }
                    return false;

                case CircuitState.HalfOpen:
                    return _halfOpenAttempts < _options.HalfOpenMaxAttempts;

                case CircuitState.Recovering:
                    var percentage = _recoveryStepIndex < _options.RecoveryTrafficSteps.Length
                        ? _options.RecoveryTrafficSteps[_recoveryStepIndex]
                        : 100;
                    return _random.Next(100) < percentage;

                default:
                    return false;
            }
        }
    }

    public void RecordSuccess(TimeSpan latency)
    {
        lock (_lock)
        {
            switch (_state)
            {
                case CircuitState.Closed:
                    // No action needed - we're healthy
                    break;

                case CircuitState.HalfOpen:
                    _halfOpenSuccesses++;
                    _halfOpenAttempts++;
                    if (_halfOpenSuccesses >= _options.HalfOpenMaxAttempts)
                    {
                        TransitionTo(CircuitState.Recovering);
                    }
                    break;

                case CircuitState.Recovering:
                    _recoveryStepSuccesses++;
                    if (_recoveryStepSuccesses >= _options.RecoveryStepSuccessThreshold)
                    {
                        _recoveryStepIndex++;
                        _recoveryStepSuccesses = 0;
                        _recoveryStepStartedAt = DateTimeOffset.UtcNow;

                        if (_recoveryStepIndex >= _options.RecoveryTrafficSteps.Length)
                        {
                            // Fully recovered
                            TransitionTo(CircuitState.Closed);
                        }
                    }
                    break;
            }
        }
    }

    public void RecordFailure(ErrorCategory category)
    {
        // Only count configured failure categories
        if (!_options.FailureCategories.Contains(category))
            return;

        lock (_lock)
        {
            switch (_state)
            {
                case CircuitState.Closed:
                    var now = DateTimeOffset.UtcNow;
                    var windowStart = now - _options.FailureWindow;

                    // Prune old failures
                    _recentFailures.RemoveAll(f => f < windowStart);
                    _recentFailures.Add(now);

                    if (_recentFailures.Count >= _options.FailureThreshold)
                    {
                        TransitionTo(CircuitState.Open);
                    }
                    break;

                case CircuitState.HalfOpen:
                    _halfOpenAttempts++;
                    // Any failure in half-open goes back to open with extended duration
                    _currentOpenDuration = TimeSpan.FromTicks(
                        (long)Math.Min(
                            _currentOpenDuration.Ticks * _options.OpenDurationMultiplier,
                            _options.MaxOpenDuration.Ticks));
                    TransitionTo(CircuitState.Open);
                    break;

                case CircuitState.Recovering:
                    // Any failure during recovery goes back to open
                    TransitionTo(CircuitState.Open);
                    break;
            }
        }
    }

    private void TransitionTo(CircuitState newState)
    {
        _state = newState;

        switch (newState)
        {
            case CircuitState.Open:
                _openedAt = DateTimeOffset.UtcNow;
                break;

            case CircuitState.HalfOpen:
                _halfOpenSuccesses = 0;
                _halfOpenAttempts = 0;
                break;

            case CircuitState.Recovering:
                _recoveryStepIndex = 0;
                _recoveryStepSuccesses = 0;
                _recoveryStepStartedAt = DateTimeOffset.UtcNow;
                break;

            case CircuitState.Closed:
                _recentFailures.Clear();
                _currentOpenDuration = _options.OpenDuration; // Reset backoff
                break;
        }
    }
}
