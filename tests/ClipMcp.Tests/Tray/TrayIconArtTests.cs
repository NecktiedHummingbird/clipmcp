using ClipMcp.Tray;

namespace ClipMcp.Tests.Tray;

public sealed class TrayIconArtTests
{
    [Theory]
    [InlineData(16)]
    [InlineData(22)]
    [InlineData(64)]
    public void Renders_a_clipboard_with_transparent_corners(int size)
    {
        var rgba = TrayIconArt.RenderRgba(size);

        Assert.Equal(size * size * 4, rgba.Length);
        Assert.Equal(0, Alpha(rgba, size, 0, 0));                    // corner: transparent
        Assert.Equal(255, Alpha(rgba, size, size / 2, size * 19 / 20)); // board below the paper: opaque
        var center = ((size * size / 2) + size / 2) * 4;
        Assert.True(rgba[center] > 200 || rgba[center + 2] > 150);     // paper or line
    }

    [Fact]
    public void Template_variant_is_black_with_a_transparent_sheet()
    {
        const int size = 32;
        var rgba = TrayIconArt.RenderRgba(size, template: true);

        for (var i = 0; i < rgba.Length; i += 4)
        {
            Assert.Equal(0, rgba[i] | rgba[i + 1] | rgba[i + 2]);
        }

        Assert.Equal(255, Alpha(rgba, size, size / 2, size * 19 / 20)); // board below the paper
        Assert.Equal(0, Alpha(rgba, size, size / 4 + 1, size / 2)); // paper area left of the lines
    }

    [Fact]
    public void Converts_to_the_platform_byte_orders()
    {
        byte[] rgba = [1, 2, 3, 4];

        Assert.Equal([4, 1, 2, 3], TrayIconArt.ToArgbBigEndian(rgba));
        Assert.Equal([3, 2, 1, 4], TrayIconArt.ToBgra(rgba));
    }

    private static int Alpha(byte[] rgba, int size, int x, int y) => rgba[(y * size + x) * 4 + 3];
}
