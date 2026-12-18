using System.Globalization;
using System.Text.RegularExpressions;

namespace ClipMcp.Tray;

/// <summary>
/// Reads the icon from <c>assets/icon.svg</c> (embedded as resource). Only the subset the icon
/// needs is supported: rounded rectangles with a solid fill, painted in document order.
/// A full SVG renderer would cost far more binary size than the whole tray.
/// </summary>
public static partial class IconSvg
{
    /// <summary>A rounded rectangle in a unit square (0,0 = top left).</summary>
    public sealed record Shape(double Left, double Top, double Right, double Bottom, double Radius, Color Fill, bool TransparentInTemplate)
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

    public readonly record struct Color(byte R, byte G, byte B);

    private static readonly Lazy<IReadOnlyList<Shape>> EmbeddedIcon = new(LoadEmbedded);

    /// <summary>The shapes of the embedded icon.</summary>
    public static IReadOnlyList<Shape> Icon => EmbeddedIcon.Value;

    /// <exception cref="FormatException">The SVG uses something outside the supported subset.</exception>
    public static IReadOnlyList<Shape> Parse(string svg)
    {
        svg = CommentPattern().Replace(svg, string.Empty);
        var shapes = new List<Shape>();
        double width = 0, height = 0, originX = 0, originY = 0;

        foreach (Match element in ElementPattern().Matches(svg))
        {
            var name = element.Groups[1].Value;
            var attributes = AttributePattern().Matches(element.Groups[2].Value)
                .ToDictionary(match => match.Groups[1].Value, match => match.Groups[2].Value);

            switch (name)
            {
                case "svg":
                    var viewBox = Numbers(Required(attributes, "viewBox", name));
                    if (viewBox.Length != 4 || viewBox[2] <= 0 || viewBox[3] <= 0)
                    {
                        throw new FormatException("viewBox must be 'x y width height'.");
                    }

                    (originX, originY, width, height) = (viewBox[0], viewBox[1], viewBox[2], viewBox[3]);
                    break;

                case "title" or "desc":
                    break;

                case "rect":
                    if (width == 0)
                    {
                        throw new FormatException("<rect> outside of an <svg> with viewBox.");
                    }

                    var x = (Number(attributes, "x", 0) - originX) / width;
                    var y = (Number(attributes, "y", 0) - originY) / height;
                    var w = Number(attributes, "width", null) / width;
                    var h = Number(attributes, "height", null) / height;
                    var radius = Math.Min(Number(attributes, "rx", 0) / width, Math.Min(w, h) / 2);
                    shapes.Add(new Shape(
                        x, y, x + w, y + h, radius,
                        ParseColor(Required(attributes, "fill", name)),
                        attributes.GetValueOrDefault("data-template") == "transparent"));
                    break;

                default:
                    throw new FormatException($"<{name}> is not supported in the icon; use <rect> elements.");
            }
        }

        return shapes.Count > 0 ? shapes : throw new FormatException("The icon has no <rect> elements.");
    }

    internal static Color ParseColor(string value)
    {
        var hex = value.StartsWith('#') ? value[1..] : throw new FormatException($"Unsupported fill '{value}'; use #rgb or #rrggbb.");
        if (hex.Length == 3)
        {
            hex = string.Concat(hex.Select(c => new string(c, 2)));
        }

        if (hex.Length != 6 || !uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
        {
            throw new FormatException($"Unsupported fill '{value}'; use #rgb or #rrggbb.");
        }

        return new Color((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    }

    private static IReadOnlyList<Shape> LoadEmbedded()
    {
        using var stream = typeof(IconSvg).Assembly.GetManifestResourceStream("icon.svg")
            ?? throw new InvalidOperationException("The icon resource is missing.");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    private static string Required(Dictionary<string, string> attributes, string name, string element) =>
        attributes.TryGetValue(name, out var value) ? value : throw new FormatException($"<{element}> needs '{name}'.");

    private static double Number(Dictionary<string, string> attributes, string name, double? fallback)
    {
        if (!attributes.TryGetValue(name, out var text))
        {
            return fallback ?? throw new FormatException($"<rect> needs '{name}'.");
        }

        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new FormatException($"'{name}' must be a plain number (no units), not '{text}'.");
    }

    private static double[] Numbers(string text) =>
        text.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries)
            .Select(part => double.Parse(part, NumberStyles.Float, CultureInfo.InvariantCulture))
            .ToArray();

    [GeneratedRegex("<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex CommentPattern();

    /// <summary>Opening or self-closing tags; closing tags and the XML declaration are skipped.</summary>
    [GeneratedRegex(@"<([A-Za-z][\w:-]*)([^>]*)>")]
    private static partial Regex ElementPattern();

    [GeneratedRegex(@"([\w:-]+)\s*=\s*""([^""]*)""")]
    private static partial Regex AttributePattern();
}
