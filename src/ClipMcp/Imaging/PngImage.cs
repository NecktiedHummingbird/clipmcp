using System.Buffers.Binary;

namespace ClipMcp.Imaging;

/// <summary>Minimal PNG header inspection, so we do not need an image library.</summary>
public static class PngImage
{
    private static ReadOnlySpan<byte> Signature => [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    public static bool HasPngSignature(ReadOnlySpan<byte> data) => data.StartsWith(Signature);

    /// <summary>Reads width and height from the IHDR chunk, which must come first in every PNG.</summary>
    public static bool TryReadSize(ReadOnlySpan<byte> data, out int width, out int height)
    {
        width = height = 0;

        // signature (8) + chunk length (4) + "IHDR" (4) + width (4) + height (4)
        if (data.Length < 24 || !HasPngSignature(data) || !data.Slice(12, 4).SequenceEqual("IHDR"u8))
        {
            return false;
        }

        width = BinaryPrimitives.ReadInt32BigEndian(data.Slice(16, 4));
        height = BinaryPrimitives.ReadInt32BigEndian(data.Slice(20, 4));
        return width > 0 && height > 0;
    }
}
