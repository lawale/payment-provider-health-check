namespace PaymentProviderHealthCheck.Core.Providers;

public sealed class ProviderRegistry
{
    private readonly Dictionary<string, ProviderRegistration> _providers = new(StringComparer.OrdinalIgnoreCase);

    public void Register(ProviderRegistration registration)
    {
        ArgumentNullException.ThrowIfNull(registration);
        _providers[registration.ProviderId] = registration;
    }

    public ProviderRegistration? GetProvider(string providerId) =>
        _providers.GetValueOrDefault(providerId);

    public IReadOnlyList<ProviderRegistration> GetAll() => _providers.Values.ToList();

    public IReadOnlyList<ProviderRegistration> GetEligible(string paymentMethod, string currency) =>
        _providers.Values
            .Where(p => p.SupportedPaymentMethods.Contains(paymentMethod) &&
                        p.SupportedCurrencies.Contains(currency))
            .ToList();
}
