using ClipMcp.Imaging;

namespace ClipMcp.Tests.Imaging;

public sealed class PngEncoderTests
{
    [Fact]
    public void Encoded_image_decodes_to_the_same_pixels()
    {
        byte[] rgba =
        [
            255, 0, 0, 255, 0, 255, 0, 128, 0, 0, 255, 0,
            10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110, 120,
        ];

        var png = PngEncoder.EncodeRgba(3, 2, rgba);

        Assert.True(PngImage.TryReadSize(png, out var width, out var height));
        Assert.Equal((3, 2), (width, height));
        Assert.True(PngDecoder.TryDecodeBgra(png, out _, out _, out var bgra));
        for (var i = 0; i < rgba.Length; i += 4)
        {
            Assert.Equal([rgba[i + 2], rgba[i + 1], rgba[i], rgba[i + 3]], bgra[i..(i + 4)]);
        }
    }

    [Fact]
    public void Crc32_matches_the_reference_value()
    {
        // Well-known check value of CRC-32/ISO-HDLC, the CRC used by PNG and zlib.
        Assert.Equal(0xCBF43926u, PngEncoder.Crc32("123456789"u8));
    }
}
