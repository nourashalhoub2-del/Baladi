using Baladi.SharedContracts.Messages;

namespace Baladi.CitizenPortal.Services.Payments;

public interface IPaymentProvider
{
    string Category { get; }
    string Mode { get; }
    string DisplayName { get; }
}

public interface IMunicipalPaymentProvider : IPaymentProvider
{
}

public interface ITaxPaymentProvider : IPaymentProvider
{
    PaymentInquiry Inquire(string reference);
}

public interface IElectricityPaymentProvider : IPaymentProvider
{
    PaymentInquiry Inquire(string reference);
}

public interface IWaterPaymentProvider : IPaymentProvider
{
    PaymentInquiry Inquire(string reference);
}

public sealed record PaymentInquiry(bool Found, string Mode, string Message, decimal? Amount, string? Currency, string? Reference);

/// <summary>
/// Municipal invoices use amounts configured by staff. Checkout is a labelled sandbox.
/// </summary>
public sealed class SandboxMunicipalPaymentProvider : IMunicipalPaymentProvider
{
    public string Category => PaymentCategories.MunicipalFee;
    public string Mode => PaymentProviderModes.Sandbox;
    public string DisplayName => "Municipal fees (sandbox simulation)";
}

/// <summary>
/// No official Darayeb, electricity, or water API is configured.
/// A bill is returned only when the reference exists in the municipality sandbox catalog.
/// </summary>
public sealed class CatalogSandboxProvider : ITaxPaymentProvider, IElectricityPaymentProvider, IWaterPaymentProvider
{
    private readonly string _category;
    private readonly IReadOnlyList<SandboxBillEntry> _entries;

    public CatalogSandboxProvider(string category, string displayName, IEnumerable<SandboxBillEntry> entries)
    {
        _category = category;
        DisplayName = displayName;
        _entries = entries.Where(item => item.Category == category).ToList();
        Mode = _entries.Count == 0 ? PaymentProviderModes.Unavailable : PaymentProviderModes.Sandbox;
    }

    public string Category => _category;
    public string Mode { get; }
    public string DisplayName { get; }

    public PaymentInquiry Inquire(string reference)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            return new PaymentInquiry(false, Mode, "Enter the account or bill reference.", null, null, null);
        }

        var match = _entries.FirstOrDefault(item => string.Equals(item.Reference, reference.Trim(), StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            return new PaymentInquiry(false, PaymentProviderModes.Unavailable,
                "No live provider is connected, and this reference is not in the sandbox catalog. No balance was retrieved.",
                null, null, reference.Trim());
        }

        return new PaymentInquiry(true, PaymentProviderModes.Sandbox,
            "Sandbox simulation. This is not a settlement with the official provider.",
            match.Amount, match.Currency, match.Reference);
    }
}

public sealed class SandboxBillCatalog
{
    public List<SandboxBillEntry> Bills { get; set; } = [];
}

public sealed class SandboxBillEntry
{
    public string Category { get; set; } = string.Empty;
    public string Reference { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "LBP";
}
