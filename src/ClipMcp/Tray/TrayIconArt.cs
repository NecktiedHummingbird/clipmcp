namespace ClipMcp.Tray;

/// <summary>
/// Rasterizes the icon from <c>assets/icon.svg</c> (see <see cref="IconSvg"/>) at any size,
/// for every platform's tray, and converts the pixels to the platforms' byte orders.
/// </summary>
public static class TrayIconArt
{
    private const int Supersampling = 4;

    private static readonly Rgba Black = new(0, 0, 0, 0xFF);
    private static readonly Rgba Transparent = new(0, 0, 0, 0);

    /// <summary>
    /// Renders the icon as straight RGBA pixels, top row first.
    /// </summary>
    /// <param name="template">
    /// Black and transparent only, for the macOS menu bar, which tints "template" images itself
    /// to match light and dark mode.
    /// </param>
    public static byte[] RenderRgba(int size, bool template = false) => RenderRgba(IconSvg.Icon, size, template);

    internal static byte[] RenderRgba(IReadOnlyList<IconSvg.Shape> svgShapes, int size, bool template)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);

        var shapes = svgShapes.Select(shape => (Shape: shape, Color: ColorOf(shape, template))).ToArray();
        var pixels = new byte[size * size * 4];
        const int samples = Supersampling * Supersampling;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                // Average premultiplied colors of the subsamples for smooth (anti-aliased) edges.
                double r = 0, g = 0, b = 0, a = 0;
                for (var sy = 0; sy < Supersampling; sy++)
                {
                    for (var sx = 0; sx < Supersampling; sx++)
                    {
                        var px = (x + (sx + 0.5) / Supersampling) / size;
                        var py = (y + (sy + 0.5) / Supersampling) / size;
                        var color = Transparent;
                        foreach (var (shape, shapeColor) in shapes)
                        {
                            if (shape.Contains(px, py))
                            {
                                color = shapeColor;
                            }
                        }

                        var alpha = color.A / 255.0;
                        r += color.R * alpha;
                        g += color.G * alpha;
                        b += color.B * alpha;
                        a += alpha;
                    }
                }

                var offset = (y * size + x) * 4;
                if (a > 0)
                {
                    pixels[offset] = (byte)Math.Round(r / a);
                    pixels[offset + 1] = (byte)Math.Round(g / a);
                    pixels[offset + 2] = (byte)Math.Round(b / a);
                    pixels[offset + 3] = (byte)Math.Round(a / samples * 255);
                }
            }
        }

        return pixels;
    }

    private static Rgba ColorOf(IconSvg.Shape shape, bool template) => template
        ? shape.TransparentInTemplate ? Transparent : Black
        : new Rgba(shape.Fill.R, shape.Fill.G, shape.Fill.B, 0xFF);

    /// <summary>RGBA to ARGB with the bytes in network order, as StatusNotifierItem expects.</summary>
    public static byte[] ToArgbBigEndian(ReadOnlySpan<byte> rgba)
    {
        var argb = new byte[rgba.Length];
        for (var i = 0; i < rgba.Length; i += 4)
        {
            argb[i] = rgba[i + 3];
            argb[i + 1] = rgba[i];
            argb[i + 2] = rgba[i + 1];
            argb[i + 3] = rgba[i + 2];
        }

        return argb;
    }

    /// <summary>RGBA to BGRA, the byte order of a Windows 32-bit bitmap.</summary>
    public static byte[] ToBgra(ReadOnlySpan<byte> rgba)
    {
        var bgra = new byte[rgba.Length];
        for (var i = 0; i < rgba.Length; i += 4)
        {
            bgra[i] = rgba[i + 2];
            bgra[i + 1] = rgba[i + 1];
            bgra[i + 2] = rgba[i];
            bgra[i + 3] = rgba[i + 3];
        }

        return bgra;
    }

    private readonly record struct Rgba(byte R, byte G, byte B, byte A);
}
