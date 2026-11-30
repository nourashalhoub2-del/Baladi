using System.ComponentModel.DataAnnotations;
using Baladi.SharedContracts.Permits;
using Baladi.CitizenPortal.Models;
namespace Baladi.CitizenPortal.ViewModels;
public sealed class CreatePermitViewModel
{
    [Required] public string SubmissionToken { get; set; } = "";
    [EnumDataType(typeof(PermitKind))] public PermitKind Kind { get; set; }
    [Required, StringLength(200)] public string Subject { get; set; } = "";
    [Required, StringLength(2000)] public string Details { get; set; } = "";
    public List<IFormFile> Files { get; set; } = [];
}
public sealed class PermitInformationViewModel
{
    [Required] public string SubmissionToken { get; set; } = "";
    [Required, Range(1, long.MaxValue)] public long? ExpectedVersion { get; set; }
    [Required, StringLength(2000)] public string Note { get; set; } = "";
    public List<IFormFile> Files { get; set; } = [];
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever] public PermitRequest? Request { get; set; }
}
public sealed class PermitDetailsViewModel
{
    public required PermitRequest Request { get; init; }
    public IReadOnlyList<PermitSubmission> Submissions { get; init; } = [];
    public IReadOnlyList<PermitAttachment> Attachments { get; init; } = [];
}
