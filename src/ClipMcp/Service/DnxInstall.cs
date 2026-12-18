namespace ClipMcp.Service;

/// <summary>
/// clipmcp started with <c>dnx NecktiedHummingbird.clipmcp</c> runs from the NuGet package cache,
/// in a folder that carries the version (…/necktiedhummingbird.clipmcp.linux-x64/0.3.0/tools/…).
/// A login entry must not point there: after an update or a cache cleanup it would start an old
/// version or nothing. It runs dnx instead, which starts the newest version.
/// </summary>
public static class DnxInstall
{
    public const string PackageId = "NecktiedHummingbird.clipmcp";

    /// <summary>True if the executable lies in a NuGet package folder of this package.</summary>
    public static bool IsPackageCachePath(string processPath)
    {
        var parts = processPath.Split('/', '\\');
        var package = Array.FindIndex(parts, part => part.StartsWith(PackageId, StringComparison.OrdinalIgnoreCase));
        // <package id>[.<rid>]/<version>/tools/...
        return package >= 0 && package + 2 < parts.Length && parts[package + 2] == "tools";
    }

    /// <summary>
    /// The dotnet executable from the PATH, as found there (a symlink such as /usr/bin/dotnet stays
    /// valid across SDK updates). The login environment may have a shorter PATH (macOS), so the
    /// entry needs the full path.
    /// </summary>
    public static string? FindDotnet(string? path, bool windows, Func<string, bool> fileExists)
    {
        // Separator from the parameter, not from Path: the result must not depend on the OS running the tests.
        var suffix = windows ? @"\dotnet.exe" : "/dotnet";
        foreach (var directory in (path ?? string.Empty).Split(windows ? ';' : ':', StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = directory.Trim('"').TrimEnd('/', '\\') + suffix;
            if (fileExists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>Arguments for dotnet: run the newest version of the package with <paramref name="arguments"/>.</summary>
    public static IReadOnlyList<string> DnxArguments(params string[] arguments) =>
        ["dnx", PackageId, "--yes", "--", .. arguments];
}
