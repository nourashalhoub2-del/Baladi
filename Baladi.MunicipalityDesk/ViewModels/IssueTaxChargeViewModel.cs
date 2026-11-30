using System.ComponentModel.DataAnnotations;
using Baladi.SharedContracts.Finance;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
namespace Baladi.MunicipalityDesk.ViewModels;
public sealed class IssueTaxChargeViewModel
{
    [Required] public string SubmissionToken { get; set; } = "";
    public Guid BillingAccountId { get; set; }
    [EnumDataType(typeof(ChargeKind))] public ChargeKind Kind { get; set; }
    [Required, StringLength(500)] public string Description { get; set; } = "";
    [Range(typeof(decimal), "0.01", "1000000000")] public decimal Amount { get; set; }
    [Required, RegularExpression("^(USD|LBP)$")] public string Currency { get; set; } = "USD";
    [Required, Display(Name = "Due date/time (UTC)")] public DateTime? DueAtUtc { get; set; } = DateTime.UtcNow.AddDays(30);
    [BindNever] public IReadOnlyList<SelectListItem> Citizens { get; set; } = [];
}
public sealed class VoidTaxChargeViewModel
{
    [Required, Range(1, long.MaxValue)] public long? ExpectedVersion { get; set; }
    [Required, StringLength(200)] public string Reason { get; set; } = "";
}
