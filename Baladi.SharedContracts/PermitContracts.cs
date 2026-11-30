using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
namespace Baladi.SharedContracts.Permits;
public enum PermitKind { ResidenceCertificate, BuildingPermit, BusinessPermit, OtherDocument }
public enum PermitStatus { Submitted, UnderReview, NeedsInformation, Approved, Rejected }
public enum SubmissionOutcome { Pending, Accepted, Rejected }
public static class PermitRoutes
{
    public const string MunicipalQueue = "municipality.permits.queue";
    public const string CitizenQueue = "citizen.permits.queue";
    public const string Submitted = "permit.request.submitted";
    public const string Information = "permit.information.submitted";
    public const string Changed = "permit.request.changed";
}
public sealed record PermitFile(Guid Id, string FileName, string ContentType, byte[] Content, string Sha256);
public sealed record PermitRequestSubmitted(Guid MessageId, Guid AggregateId, string FullName, string Email,
    PermitKind Kind, string Subject, string Details, DateTimeOffset CreatedAtUtc, PermitFile[] Files);
public sealed record PermitInformationSubmitted(Guid MessageId, Guid AggregateId, long ExpectedVersion,
    string Note, DateTimeOffset CreatedAtUtc, PermitFile[] Files);
public sealed record PermitRequestChanged(Guid MessageId, Guid AggregateId, PermitStatus PermitStatus, long Version,
    string StaffNote, DateTimeOffset UpdatedAtUtc, Guid? SubmissionId = null, SubmissionOutcome? SubmissionOutcome = null,
    string? SubmissionReason = null);
public static class PermitRules
{
    public const int MaxFileBytes = 256 * 1024;
    public const int MaxFilesPerSubmission = 2;
    public const int MaxFilesPerRequest = 20;
    public static void Id(Guid id) { if (id == Guid.Empty) throw new ValidationException("Invalid document request identifier."); }
    public static void Text(string? value, int length)
    { if (string.IsNullOrWhiteSpace(value) || value.Length > length) throw new ValidationException("Invalid document request text."); }
    public static void Time(DateTimeOffset value)
    { if (value == default || value.Offset != TimeSpan.Zero || value > DateTimeOffset.UtcNow.AddMinutes(5)) throw new ValidationException("Invalid UTC submission time."); }
    public static bool Terminal(PermitStatus value) => value is PermitStatus.Approved or PermitStatus.Rejected;
    public static string Detect(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0 || bytes.Length > MaxFileBytes)
            throw new ValidationException("Each file must be between 1 byte and 256 KB.");
        if (bytes.Length > 16 && bytes.AsSpan(0,5).SequenceEqual("%PDF-"u8)
            && Encoding.Latin1.GetString(bytes).TrimEnd().EndsWith("%%EOF", StringComparison.Ordinal)) return "application/pdf";
        return ReportPhoto.Validate(bytes)!;
    }
    public static string Name(string original, string type)
    {
        var name = Path.GetFileNameWithoutExtension(Path.GetFileName(original.Replace('\\','/')));
        name = Regex.Replace(name, "[^A-Za-z0-9._ -]", "_").Trim(' ', '.');
        if (name.Length == 0) name = "attachment";
        if (name.Length > 80) name = name[..80];
        return name + (type == "application/pdf" ? ".pdf" : type == "image/png" ? ".png" : ".jpg");
    }
    public static string Hash(byte[] content) => Convert.ToHexString(SHA256.HashData(content));
    public static void Files(PermitFile[]? files, bool required)
    {
        if (files is null || files.Any(f => f is null) || files.Length > MaxFilesPerSubmission || (required && files.Length == 0))
            throw new ValidationException("Attach one or two supporting files (PDF, PNG or JPEG). Replies may omit files.");
        if (files.Select(x => x.Id).Distinct().Count() != files.Length) throw new ValidationException("Duplicate attachment identifiers.");
        foreach (var f in files)
        {
            Id(f.Id); Text(f.FileName,100);
            var type = Detect(f.Content);
            if (type != f.ContentType || Name(f.FileName, type) != f.FileName || Hash(f.Content) != f.Sha256)
                throw new ValidationException("Invalid attachment metadata or content hash.");
        }
    }
}
