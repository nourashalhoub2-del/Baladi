using Baladi.MunicipalityDesk.Models;
namespace Baladi.MunicipalityDesk.ViewModels;
public sealed class MunicipalBillingIndexViewModel
{
    public IReadOnlyList<TaxCharge> Charges { get; init; } = [];
    public IReadOnlyList<BillingAccount> Citizens { get; init; } = [];
}
public sealed class MunicipalChargeDetailsViewModel
{
    public required TaxCharge Charge { get; init; }
    public required BillingAccount Citizen { get; init; }
    public IReadOnlyList<TaxPayment> Payments { get; init; } = [];
    public string IssuedByName { get; init; } = "Municipal staff";
    public string? VoidedByName { get; init; }
    public VoidTaxChargeViewModel VoidForm { get; init; } = new();
}
