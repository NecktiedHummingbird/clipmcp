using ClipMcp.Imaging;

namespace ClipMcp.Tests.Imaging;

public sealed class PngTests
{
    [Fact]
    public void TryReadSize_reads_dimensions_from_header()
    {
        var png = TestPng.Create(3, 2, colorType: 0, pixels: new byte[6]);

        Assert.True(PngImage.TryReadSize(png, out var width, out var height));
        Assert.Equal((3, 2), (width, height));
    }

    [Fact]
    public void TryReadSize_rejects_non_png_data()
    {
        Assert.False(PngImage.TryReadSize("GIF89a not a png at all"u8, out _, out _));
        Assert.False(PngImage.TryReadSize([], out _, out _));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Decodes_rgba_with_every_basic_filter(int filter)
    {
        byte[] rgba =
        [
            255, 0, 0, 255,    0, 255, 0, 128,
            0, 0, 255, 0,      10, 20, 30, 40,
        ];
        var png = TestPng.Create(2, 2, colorType: 6, rgba, filter);

        Assert.True(PngDecoder.TryDecodeBgra(png, out var width, out var height, out var bgra));

        Assert.Equal((2, 2), (width, height));
        Assert.Equal(
            new byte[] { 0, 0, 255, 255, 0, 255, 0, 128, 255, 0, 0, 0, 30, 20, 10, 40 },
            bgra);
    }

    [Fact]
    public void Decodes_rgb_and_gray()
    {
        var rgb = TestPng.Create(1, 1, colorType: 2, [1, 2, 3]);
        Assert.True(PngDecoder.TryDecodeBgra(rgb, out _, out _, out var bgra));
        Assert.Equal(new byte[] { 3, 2, 1, 255 }, bgra);

        var gray = TestPng.Create(1, 1, colorType: 4, [7, 9]);
        Assert.True(PngDecoder.TryDecodeBgra(gray, out _, out _, out bgra));
        Assert.Equal(new byte[] { 7, 7, 7, 9 }, bgra);
    }

    [Fact]
    public void Decodes_palette_with_transparency()
    {
        var png = TestPng.Create(2, 1, colorType: 3, [1, 0],
            palette: [10, 20, 30, 40, 50, 60],
            transparency: [255, 0]);

        Assert.True(PngDecoder.TryDecodeBgra(png, out _, out _, out var bgra));

        Assert.Equal(new byte[] { 60, 50, 40, 0, 30, 20, 10, 255 }, bgra);
    }

    [Fact]
    public void Returns_false_for_garbage()
    {
        Assert.False(PngDecoder.TryDecodeBgra("not a png"u8, out _, out _, out _));
    }
}
