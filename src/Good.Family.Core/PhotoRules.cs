using System.Buffers.Binary;

namespace Good.Family.Core;

/// <summary>Stored avatar photos are normalized square JPEG or PNG images.</summary>
public static class PhotoRules
{
    public const int NormalizedSize = 384;
    public const int MaxBytes = 200 * 1024;
    private const int MaxStoredDimension = 1024;

    public static bool IsAcceptable(ReadOnlySpan<byte> bytes) =>
        bytes.Length is > 0 and <= MaxBytes
        && TryReadSize(bytes, out var width, out var height)
        && width is > 0 and <= MaxStoredDimension
        && height is > 0 and <= MaxStoredDimension;

    public static bool TryReadSize(ReadOnlySpan<byte> bytes, out int width, out int height)
    {
        width = height = 0;
        ReadOnlySpan<byte> png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (bytes.StartsWith(png))
        {
            if (bytes.Length < 33 || !bytes.Slice(12, 4).SequenceEqual("IHDR"u8))
            {
                return false;
            }

            width = BinaryPrimitives.ReadInt32BigEndian(bytes[16..]);
            height = BinaryPrimitives.ReadInt32BigEndian(bytes[20..]);
            return true;
        }

        if (bytes.Length < 4 || bytes[0] != 0xFF || bytes[1] != 0xD8)
        {
            return false;
        }

        var i = 2;
        while (i + 9 < bytes.Length)
        {
            if (bytes[i] != 0xFF)
            {
                return false;
            }

            var marker = bytes[i + 1];
            if (marker == 0xFF)
            {
                i++;
                continue;
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(bytes[(i + 2)..]);
            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
            {
                height = BinaryPrimitives.ReadUInt16BigEndian(bytes[(i + 5)..]);
                width = BinaryPrimitives.ReadUInt16BigEndian(bytes[(i + 7)..]);
                return true;
            }

            if (length < 2 || marker == 0xDA)
            {
                return false;
            }

            i += 2 + length;
        }

        return false;
    }
}
