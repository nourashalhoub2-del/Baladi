using System.ComponentModel.DataAnnotations;
using System.Buffers.Binary;
namespace Baladi.SharedContracts;

public static class ReportPhoto
{
    public const int MaxBytes = 512 * 1024;
    public static string? Validate(byte[]? bytes)
    {
        if (bytes is null) return null;
        if (bytes.Length == 0 || bytes.Length > MaxBytes)
            throw new ValidationException("Photo must be between 1 byte and 512 KB.");
        if (bytes.Length >= 24 && bytes.AsSpan(0, 8).SequenceEqual(new byte[] {137,80,78,71,13,10,26,10})
            && bytes.AsSpan(12,4).SequenceEqual("IHDR"u8))
        {
            Dimensions(BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16,4)),
                BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20,4)));
            return "image/png";
        }
        if (bytes.Length >= 4 && bytes[0] == 255 && bytes[1] == 216 && bytes[2] == 255
            && bytes[^2] == 255 && bytes[^1] == 217)
        {
            // Find a JPEG start-of-frame segment; never trust the extension or browser MIME type.
            for (var i = 2; i + 3 < bytes.Length;)
            {
                if (bytes[i++] != 255) break;
                while (i < bytes.Length && bytes[i] == 255) i++;
                if (i >= bytes.Length) break;
                var marker = bytes[i++];
                if (marker is 0xD9 or 0xDA) break;
                if (marker == 0x01 || marker is >= 0xD0 and <= 0xD7) continue;
                if (i + 2 > bytes.Length) break;
                var length = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(i,2));
                if (length < 2 || i + length > bytes.Length) break;
                if (marker is >= 0xC0 and <= 0xCF && marker is not (0xC4 or 0xC8 or 0xCC))
                {
                    if (length < 8) break;
                    Dimensions(BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(i+5,2)),
                        BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(i+3,2)));
                    return "image/jpeg";
                }
                i += length;
            }
        }
        throw new ValidationException("Only PNG and JPEG photos are accepted.");
    }
    private static void Dimensions(uint width, uint height)
    {
        if (width == 0 || height == 0 || width > 4096 || height > 4096)
            throw new ValidationException("Photo dimensions must be between 1 and 4096 pixels per side.");
    }
}
