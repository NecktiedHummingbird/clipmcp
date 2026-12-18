using System.Globalization;
using System.Xml.Linq;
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
        Assert.Equal(255, Alpha(rgba, size, size / 2, size * 9 / 10)); // board: opaque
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

        Assert.Equal(255, Alpha(rgba, size, size / 2, size * 9 / 10)); // board
        Assert.Equal(0, Alpha(rgba, size, size * 3 / 10 + 1, size / 2)); // paper area left of the lines
    }

    [Fact]
    public void Converts_to_the_platform_byte_orders()
    {
        byte[] rgba = [1, 2, 3, 4];

        Assert.Equal([4, 1, 2, 3], TrayIconArt.ToArgbBigEndian(rgba));
        Assert.Equal([3, 2, 1, 4], TrayIconArt.ToBgra(rgba));
    }

    [Fact]
    public void Svg_shows_the_same_shapes_as_the_drawing_code()
    {
        var svg = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "icon.svg"));
        var rects = svg.Descendants(XName.Get("rect", "http://www.w3.org/2000/svg")).ToList();
        var shapes = TrayIconArt.Shapes(template: false);

        Assert.Equal(shapes.Length, rects.Count);
        for (var i = 0; i < shapes.Length; i++)
        {
            var (shape, rect) = (shapes[i], rects[i]);
            Assert.Equal(shape.Left * 100, Number(rect, "x"), 6);
            Assert.Equal(shape.Top * 100, Number(rect, "y"), 6);
            Assert.Equal((shape.Right - shape.Left) * 100, Number(rect, "width"), 6);
            Assert.Equal((shape.Bottom - shape.Top) * 100, Number(rect, "height"), 6);
            Assert.Equal(shape.Radius * 100, Number(rect, "rx"), 6);
            Assert.Equal($"#{shape.Color.R:X2}{shape.Color.G:X2}{shape.Color.B:X2}", (string?)rect.Attribute("fill"));
        }

        static double Number(XElement element, string name) =>
            double.Parse((string)element.Attribute(name)!, CultureInfo.InvariantCulture);
    }

    private static int Alpha(byte[] rgba, int size, int x, int y) => rgba[(y * size + x) * 4 + 3];
}
