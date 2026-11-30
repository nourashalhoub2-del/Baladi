using System.ComponentModel.DataAnnotations;
using Baladi.SharedContracts.Permits;
using Baladi.MunicipalityDesk.Models;
namespace Baladi.MunicipalityDesk.ViewModels;
public sealed class ReviewPermitViewModel
{
    [Required, Range(1, long.MaxValue)] public long? ExpectedVersion { get; set; }
    [EnumDataType(typeof(PermitStatus))] public PermitStatus Status { get; set; } = PermitStatus.UnderReview;
    [Required, StringLength(1000)] public string Note { get; set; } = "";
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever] public PermitRequest? Request { get; set; }
}
public sealed class PermitDetailsViewModel
{
    public required PermitRequest Request { get; init; }
    public IReadOnlyList<PermitSubmission> Submissions { get; init; } = [];
    public IReadOnlyList<PermitAttachment> Attachments { get; init; } = [];
    public IReadOnlyList<PermitReview> Reviews { get; init; } = [];
}
