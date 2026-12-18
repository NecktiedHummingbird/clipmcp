using System.Net;
using System.Text.RegularExpressions;

namespace ClipMcp.Core;

/// <summary>Creates a short title when the agent does not provide one.</summary>
public static partial class TitleGenerator
{
    public const int MaxLength = 60;

    /// <summary>First non-empty line, shortened to <see cref="MaxLength"/> characters.</summary>
    public static string FromText(string text)
    {
        var firstLine = text
            .Split('\n')
            .Select(line => line.Trim())
            .FirstOrDefault(line => line.Length > 0);

        return firstLine is null ? "(empty)" : Shorten(WhitespaceRegex().Replace(firstLine, " "));
    }

    /// <summary>Visible text of the HTML (tags removed, entities decoded).</summary>
    public static string FromHtml(string html) =>
        FromText(WebUtility.HtmlDecode(TagRegex().Replace(html, "\n")));

    public static string ForImage(string? fileName, int width, int height) =>
        string.IsNullOrWhiteSpace(fileName) ? $"Image {width}×{height}" : Shorten(fileName);

    public static string Normalize(string title) => Shorten(WhitespaceRegex().Replace(title.Trim(), " "));

    private static string Shorten(string value) =>
        value.Length <= MaxLength ? value : value[..(MaxLength - 1)].TrimEnd() + "…";

    [GeneratedRegex(@"<[^>]*>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
