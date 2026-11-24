using System.ComponentModel.DataAnnotations;
using Baladi.CitizenPortal.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
namespace Baladi.CitizenPortal.ViewModels;
public enum SimulationOutcome { Approved, Declined }
public sealed class PayTaxViewModel
{
    [Required] public string PaymentToken { get; set; } = "";
    [EnumDataType(typeof(SimulationOutcome))] public SimulationOutcome Simulation { get; set; }
    [BindNever] public TaxCharge? Charge { get; set; }
}
public sealed class BillingIndexViewModel
{
    public BillingAccount? Account { get; init; }
    public IReadOnlyList<TaxCharge> Charges { get; init; } = [];
}
public sealed class BillingDetailsViewModel
{
    public required TaxCharge Charge { get; init; }
    public IReadOnlyList<TaxPayment> Payments { get; init; } = [];
}
