namespace Baladi.MunicipalityDesk.Models;
public sealed class PermitAttachment
{
    public Guid Id { get; set; }
    public Guid RequestId { get; set; }
    public Guid SubmissionId { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public byte[] Content { get; set; } = [];
    public string Sha256 { get; set; } = "";
}
