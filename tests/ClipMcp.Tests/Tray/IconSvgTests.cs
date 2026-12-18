using ClipMcp.Tray;

namespace ClipMcp.Tests.Tray;

public sealed class IconSvgTests
{
    [Fact]
    public void Embedded_icon_is_within_the_supported_subset()
    {
        var shapes = IconSvg.Icon;

        Assert.NotEmpty(shapes);
        Assert.All(shapes, shape =>
        {
            Assert.InRange(shape.Left, 0, 1);
            Assert.InRange(shape.Bottom, 0, 1);
        });
    }

    [Fact]
    public void Rect_is_scaled_from_the_view_box_to_the_unit_square()
    {
        var shapes = IconSvg.Parse("""
            <?xml version="1.0"?>
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 200 100">
              <!-- <circle/> in a comment is ignored -->
              <title>test</title>
              <rect x="20" y="10" width="100" height="50" rx="10" fill="#0a0" data-template="transparent"/>
              <rect width="200" height="100" fill="#123456"></rect>
            </svg>
            """);

        Assert.Equal(2, shapes.Count);
        Assert.Equal(new IconSvg.Shape(0.1, 0.1, 0.6, 0.6, 0.05, new IconSvg.Color(0, 0xAA, 0), true), shapes[0]);
        Assert.Equal(new IconSvg.Shape(0, 0, 1, 1, 0, new IconSvg.Color(0x12, 0x34, 0x56), false), shapes[1]);
    }

    [Theory]
    [InlineData("""<svg viewBox="0 0 10 10"><circle cx="5" cy="5" r="5" fill="#000"/></svg>""", "circle")]
    [InlineData("""<svg viewBox="0 0 10 10"><rect width="5" height="5" fill="red"/></svg>""", "fill")]
    [InlineData("""<svg viewBox="0 0 10 10"><rect width="5px" height="5" fill="#000"/></svg>""", "width")]
    [InlineData("""<svg><rect width="5" height="5" fill="#000"/></svg>""", "viewBox")]
    public void Unsupported_svg_is_rejected_with_a_clear_message(string svg, string hint)
    {
        var error = Assert.Throws<FormatException>(() => IconSvg.Parse(svg));

        Assert.Contains(hint, error.Message);
    }
}
