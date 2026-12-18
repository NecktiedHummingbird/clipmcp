using System.Runtime.InteropServices;

namespace ClipMcp.Configuration;

/// <summary>
/// The user's language for texts outside the browser (tray menu). The app runs with invariant
/// globalization, so <c>CultureInfo.CurrentUICulture</c> does not know it; we ask the system.
/// </summary>
public static partial class SystemLanguage
{
    /// <summary>The configured language if supported, else the system language, else English.</summary>
    public static string Resolve(string? configured) =>
        AppConfig.NormalizeLanguage(configured) ?? Detect() ?? AppConfig.SupportedLanguages[0];

    /// <summary>The first supported language of the user, or null.</summary>
    public static string? Detect()
    {
        if (OperatingSystem.IsWindows())
        {
            return FromWindowsLanguageId(GetUserDefaultUILanguage());
        }

        return FromEnvironment(Environment.GetEnvironmentVariable)
            ?? (OperatingSystem.IsMacOS() ? Tray.Mac.MacLocale.PreferredLanguage() : null);
    }

    /// <summary>
    /// POSIX locale variables in their order of precedence. LANGUAGE may list several
    /// languages ("de:en"); "C" and "POSIX" mean "no preference".
    /// </summary>
    internal static string? FromEnvironment(Func<string, string?> getEnvironmentVariable)
    {
        foreach (var name in (string[])["LANGUAGE", "LC_ALL", "LC_MESSAGES", "LANG"])
        {
            var value = getEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(value) || value is "C" or "POSIX" || value.StartsWith("C.", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var candidate in value.Split(':'))
            {
                if (AppConfig.NormalizeLanguage(candidate) is { } language)
                {
                    return language;
                }
            }
        }

        return null;
    }

    /// <summary>The primary language of a Windows LANGID (low 10 bits).</summary>
    internal static string? FromWindowsLanguageId(ushort languageId) => (languageId & 0x3FF) switch
    {
        0x07 => "de",
        0x09 => "en",
        _ => null,
    };

    [LibraryImport("kernel32.dll")]
    private static partial ushort GetUserDefaultUILanguage();
}
