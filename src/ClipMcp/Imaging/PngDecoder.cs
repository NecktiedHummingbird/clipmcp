using System.Buffers.Binary;
using System.IO.Compression;

namespace ClipMcp.Imaging;

/// <summary>
/// Small PNG decoder for the common cases (8 bit per channel, gray/RGB/palette/alpha,
/// not interlaced). Windows needs raw pixels (CF_DIB) because many applications do not
/// accept PNG from the clipboard. Unsupported images simply return false.
/// </summary>
public static class PngDecoder
{
    private const int ColorGray = 0;
    private const int ColorRgb = 2;
    private const int ColorPalette = 3;
    private const int ColorGrayAlpha = 4;
    private const int ColorRgba = 6;

    /// <summary>Decodes to 32-bit BGRA pixels, top row first.</summary>
    public static bool TryDecodeBgra(ReadOnlySpan<byte> png, out int width, out int height, out byte[] bgra)
    {
        width = height = 0;
        bgra = [];

        if (!PngImage.HasPngSignature(png))
        {
            return false;
        }

        int bitDepth = 0, colorType = 0, interlace = 0;
        byte[]? palette = null;
        byte[]? paletteAlpha = null;
        using var compressed = new MemoryStream();

        var offset = 8;
        while (offset + 12 <= png.Length)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(png.Slice(offset, 4));
            if (length < 0 || offset + 12 + length > png.Length)
            {
                return false;
            }

            var type = png.Slice(offset + 4, 4);
            var chunk = png.Slice(offset + 8, length);
            offset += 12 + length; // length + type + data + CRC

            if (type.SequenceEqual("IHDR"u8) && length >= 13)
            {
                width = BinaryPrimitives.ReadInt32BigEndian(chunk);
                height = BinaryPrimitives.ReadInt32BigEndian(chunk[4..]);
                bitDepth = chunk[8];
                colorType = chunk[9];
                interlace = chunk[12];
            }
            else if (type.SequenceEqual("PLTE"u8))
            {
                palette = chunk.ToArray();
            }
            else if (type.SequenceEqual("tRNS"u8))
            {
                paletteAlpha = chunk.ToArray();
            }
            else if (type.SequenceEqual("IDAT"u8))
            {
                compressed.Write(chunk);
            }
            else if (type.SequenceEqual("IEND"u8))
            {
                break;
            }
        }

        var channels = colorType switch
        {
            ColorGray or ColorPalette => 1,
            ColorGrayAlpha => 2,
            ColorRgb => 3,
            ColorRgba => 4,
            _ => 0,
        };

        if (width <= 0 || height <= 0 || bitDepth != 8 || interlace != 0 || channels == 0
            || (colorType == ColorPalette && palette is null)
            || (long)width * height > 100_000_000)
        {
            return false;
        }

        var stride = width * channels;
        var raw = new byte[(stride + 1) * height]; // every row starts with a filter type byte
        try
        {
            compressed.Position = 0;
            using var zlib = new ZLibStream(compressed, CompressionMode.Decompress);
            zlib.ReadExactly(raw);
        }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException)
        {
            return false;
        }

        var pixels = new byte[stride * height];
        if (!Unfilter(raw, pixels, stride, channels, height))
        {
            return false;
        }

        bgra = ToBgra(pixels, width * height, colorType, palette, paletteAlpha);
        return true;
    }

    private static bool Unfilter(byte[] raw, byte[] pixels, int stride, int bytesPerPixel, int height)
    {
        for (var y = 0; y < height; y++)
        {
            var filter = raw[y * (stride + 1)];
            var source = raw.AsSpan(y * (stride + 1) + 1, stride);
            var row = pixels.AsSpan(y * stride, stride);
            var previous = y > 0 ? pixels.AsSpan((y - 1) * stride, stride) : Span<byte>.Empty;

            for (var x = 0; x < stride; x++)
            {
                int left = x >= bytesPerPixel ? row[x - bytesPerPixel] : 0;
                int up = previous.IsEmpty ? 0 : previous[x];
                int upLeft = !previous.IsEmpty && x >= bytesPerPixel ? previous[x - bytesPerPixel] : 0;

                int predictor = filter switch
                {
                    0 => 0,
                    1 => left,
                    2 => up,
                    3 => (left + up) / 2,
                    4 => Paeth(left, up, upLeft),
                    _ => -1,
                };

                if (predictor < 0)
                {
                    return false;
                }

                row[x] = (byte)(source[x] + predictor);
            }
        }

        return true;
    }

    private static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        var pa = Math.Abs(p - a);
        var pb = Math.Abs(p - b);
        var pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    private static byte[] ToBgra(byte[] pixels, int count, int colorType, byte[]? palette, byte[]? paletteAlpha)
    {
        var result = new byte[count * 4];
        for (var i = 0; i < count; i++)
        {
            byte r, g, b, a = 255;
            switch (colorType)
            {
                case ColorGray:
                    r = g = b = pixels[i];
                    break;
                case ColorGrayAlpha:
                    r = g = b = pixels[i * 2];
                    a = pixels[i * 2 + 1];
                    break;
                case ColorRgb:
                    r = pixels[i * 3];
                    g = pixels[i * 3 + 1];
                    b = pixels[i * 3 + 2];
                    break;
                case ColorRgba:
                    r = pixels[i * 4];
                    g = pixels[i * 4 + 1];
                    b = pixels[i * 4 + 2];
                    a = pixels[i * 4 + 3];
                    break;
                default: // palette
                    var index = pixels[i];
                    if (index * 3 + 2 < palette!.Length)
                    {
                        r = palette[index * 3];
                        g = palette[index * 3 + 1];
                        b = palette[index * 3 + 2];
                    }
                    else
                    {
                        r = g = b = 0;
                    }

                    if (paletteAlpha is not null && index < paletteAlpha.Length)
                    {
                        a = paletteAlpha[index];
                    }

                    break;
            }

            result[i * 4] = b;
            result[i * 4 + 1] = g;
            result[i * 4 + 2] = r;
            result[i * 4 + 3] = a;
        }

        return result;
    }
}
