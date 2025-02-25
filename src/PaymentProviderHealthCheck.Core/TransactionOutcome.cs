namespace PaymentProviderHealthCheck.Core;

public sealed class TransactionOutcome
{
    public required bool Success { get; init; }
    public required TimeSpan Latency { get; init; }
    public ErrorCategory? ErrorCategory { get; init; }
    public required DateTimeOffset Timestamp { get; init; }
    public string? PaymentMethod { get; init; }
    public string? BankCode { get; init; }
}
