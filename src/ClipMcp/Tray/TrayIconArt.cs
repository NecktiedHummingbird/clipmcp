namespace ClipMcp.Tray;

/// <summary>
/// The tray icon, drawn in code at any size: a clipboard with a sheet of paper and three lines.
/// Every platform gets its pixels from here, so no icon files are shipped.
/// <c>assets/icon.svg</c> shows the same shapes as vector graphic (kept in sync by a test).
/// </summary>
public static class TrayIconArt
{
    private const int Supersampling = 4;

    private static readonly Rgba Board = new(0x2B, 0x6C, 0xB0, 0xFF);
    private static readonly Rgba Clip = new(0x1A, 0x36, 0x5D, 0xFF);
    private static readonly Rgba Paper = new(0xFF, 0xFF, 0xFF, 0xFF);
    private static readonly Rgba Black = new(0, 0, 0, 0xFF);
    private static readonly Rgba Transparent = new(0, 0, 0, 0);

    /// <summary>
    /// Renders the icon as straight RGBA pixels, top row first.
    /// </summary>
    /// <param name="template">
    /// Black and transparent only, for the macOS menu bar, which tints "template" images itself
    /// to match light and dark mode.
    /// </param>
    public static byte[] RenderRgba(int size, bool template = false)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);

        var shapes = Shapes(template);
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
                        foreach (var shape in shapes)
                        {
                            if (shape.Contains(px, py))
                            {
                                color = shape.Color;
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

    /// <summary>The shapes in a unit square (0,0 = top left), painted in this order.</summary>
    internal static Shape[] Shapes(bool template) =>
    [
        new(0.17, 0.11, 0.83, 0.95, 0.11, template ? Black : Board),
        new(0.27, 0.24, 0.73, 0.85, 0.05, template ? Transparent : Paper),
        new(0.35, 0.40, 0.65, 0.46, 0.02, template ? Black : Board),
        new(0.35, 0.53, 0.65, 0.59, 0.02, template ? Black : Board),
        new(0.35, 0.66, 0.56, 0.72, 0.02, template ? Black : Board),
        new(0.35, 0.04, 0.65, 0.20, 0.05, template ? Black : Clip),
    ];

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

    internal readonly record struct Rgba(byte R, byte G, byte B, byte A);

    /// <summary>Rounded rectangle from (Left, Top) to (Right, Bottom) with corner radius.</summary>
    internal readonly record struct Shape(double Left, double Top, double Right, double Bottom, double Radius, Rgba Color)
    {
        public bool Contains(double x, double y)
        {
            if (x < Left || x > Right || y < Top || y > Bottom)
            {
                return false;
            }

            // Distance to the inner rectangle whose corners are the centers of the rounded corners.
            var dx = Math.Max(Math.Max(Left + Radius - x, x - (Right - Radius)), 0);
            var dy = Math.Max(Math.Max(Top + Radius - y, y - (Bottom - Radius)), 0);
            return dx * dx + dy * dy <= Radius * Radius;
        }
    }
}
