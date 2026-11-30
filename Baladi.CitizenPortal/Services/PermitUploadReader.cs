using System.ComponentModel.DataAnnotations;
using Baladi.SharedContracts.Permits;
namespace Baladi.CitizenPortal.Services;
public static class PermitUploadReader
{
    public static async Task<PermitFile[]> ReadAsync(IReadOnlyList<IFormFile> files, bool required, CancellationToken token)
    {
        if (files.Count > PermitRules.MaxFilesPerSubmission || (required && files.Count == 0))
            throw new ValidationException("Attach one or two PDF, PNG or JPEG files, up to 256 KB each.");
        var result = new List<PermitFile>();
        foreach (var file in files)
        {
            if (file.Length <= 0 || file.Length > PermitRules.MaxFileBytes) throw new ValidationException("Each file must be 1 byte to 256 KB.");
            await using var input = file.OpenReadStream();
            using var output = new MemoryStream();
            var buffer = new byte[8192]; int count;
            while ((count = await input.ReadAsync(buffer, token)) > 0)
            {
                if (output.Length + count > PermitRules.MaxFileBytes) throw new ValidationException("File exceeds 256 KB.");
                output.Write(buffer,0,count);
            }
            var bytes = output.ToArray(); var type = PermitRules.Detect(bytes);
            result.Add(new PermitFile(Guid.NewGuid(), PermitRules.Name(file.FileName,type),type,bytes,PermitRules.Hash(bytes)));
        }
        PermitRules.Files(result.ToArray(), required); return result.ToArray();
    }
}
