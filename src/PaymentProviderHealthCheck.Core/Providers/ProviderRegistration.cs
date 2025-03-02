namespace PaymentProviderHealthCheck.Core.Providers;

public sealed class ProviderRegistration
{
    public required string ProviderId { get; init; }
    public required string DisplayName { get; init; }
    public required HashSet<string> SupportedPaymentMethods { get; init; }
    public required HashSet<string> SupportedCurrencies { get; init; }
    public HashSet<string>? SupportedCardSchemes { get; init; }
    public HashSet<string>? SupportedCountries { get; init; }
    public decimal? TransactionFeePercentage { get; init; }
    public decimal? TransactionFeeFlat { get; init; }
    public int BasePriority { get; init; }
}
