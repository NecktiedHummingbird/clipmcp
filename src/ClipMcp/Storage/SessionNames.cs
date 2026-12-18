using System.Globalization;
using System.Text.RegularExpressions;

namespace ClipMcp.Storage;

/// <summary>Readable session names, so the history can be filtered by something other than an id.</summary>
public static partial class SessionNames
{
    public const int MaxLength = 60;

    /// <summary>Single line, trimmed, at most <see cref="MaxLength"/> characters.</summary>
    public static string Normalize(string name)
    {
        var line = Whitespace().Replace(name, " ").Trim();
        return line.Length <= MaxLength ? line : line[..(MaxLength - 1)].TrimEnd() + "…";
    }

    /// <summary>
    /// Name used until the agent or the user gives one: the folder the agent works in and the
    /// local time of the first copy, e.g. "clipboard-mcp · 2026-12-18 09:52".
    /// </summary>
    public static string Automatic(string? workingDirectory, DateTimeOffset firstCopy, TimeZoneInfo timeZone)
    {
        var time = TimeZoneInfo.ConvertTime(firstCopy, timeZone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        // Both separators on every OS: the path comes from the agent's side.
        var trimmed = workingDirectory?.TrimEnd('/', '\\') ?? string.Empty;
        var folder = trimmed[(trimmed.LastIndexOfAny(['/', '\\']) + 1)..];
        return string.IsNullOrEmpty(folder) ? time : Normalize($"{folder} · {time}");
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
