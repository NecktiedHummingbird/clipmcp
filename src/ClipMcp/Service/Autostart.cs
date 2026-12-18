using System.Runtime.Versioning;
using System.Security;
using System.Text;
using Microsoft.Win32;

namespace ClipMcp.Service;

/// <summary>
/// Starts the host when the user logs in:
/// Linux: XDG autostart entry; Windows: HKCU\…\Run; macOS: LaunchAgent.
/// The host is started with --detached, so it writes its output to host.log.
/// </summary>
public static class Autostart
{
    private const string Name = "clipmcp";
    private const string LaunchAgentLabel = "clipmcp.host";
    private const string WindowsRunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool IsEnabled() =>
        OperatingSystem.IsWindows() ? ReadWindowsRunValue() is not null : File.Exists(EntryPath());

    public static void Enable()
    {
        var (fileName, arguments) = StartCommand();

        if (OperatingSystem.IsWindows())
        {
            WriteWindowsRunValue(BuildWindowsCommand(fileName, arguments));
            return;
        }

        var path = EntryPath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, OperatingSystem.IsMacOS()
            ? BuildLaunchAgentPlist(LaunchAgentLabel, fileName, arguments)
            : BuildDesktopEntry(fileName, arguments));
    }

    /// <summary>The host command for the login entry; through dnx when installed as a NuGet tool.</summary>
    private static (string FileName, IReadOnlyList<string> Arguments) StartCommand()
    {
        var self = SelfCommand.Create("host", HostLauncher.DetachedFlag);
        if (!DnxInstall.IsPackageCachePath(self.FileName))
        {
            return self;
        }

        var dotnet = DnxInstall.FindDotnet(Environment.GetEnvironmentVariable("PATH"), OperatingSystem.IsWindows(), File.Exists)
            ?? throw new InvalidOperationException("clipmcp runs through dnx, but 'dotnet' was not found on the PATH for the login entry.");
        return (dotnet, DnxInstall.DnxArguments("host", HostLauncher.DetachedFlag));
    }

    public static void Disable()
    {
        if (OperatingSystem.IsWindows())
        {
            using var key = Registry.CurrentUser.OpenSubKey(WindowsRunKey, writable: true);
            key?.DeleteValue(Name, throwOnMissingValue: false);
            return;
        }

        File.Delete(EntryPath());
    }

    /// <summary>Where the autostart entry lives (Linux and macOS), for messages.</summary>
    public static string Location() =>
        OperatingSystem.IsWindows() ? $@"HKEY_CURRENT_USER\{WindowsRunKey}\{Name}" : EntryPath();

    // The raw string literals take the line endings of the checked-out source file (CRLF on
    // Windows); the files they become always use LF.
    internal static string BuildDesktopEntry(string fileName, IReadOnlyList<string> arguments) => $"""
        [Desktop Entry]
        Type=Application
        Name=clipmcp
        Comment=Clipboard host for AI agents
        Exec={string.Join(' ', new[] { fileName }.Concat(arguments).Select(QuoteDesktopExecArgument))}
        Terminal=false
        NoDisplay=true
        X-GNOME-Autostart-enabled=true

        """.ReplaceLineEndings("\n");

    internal static string BuildLaunchAgentPlist(string label, string fileName, IReadOnlyList<string> arguments)
    {
        var programArguments = new StringBuilder();
        foreach (var argument in new[] { fileName }.Concat(arguments))
        {
            programArguments.Append("        <string>").Append(SecurityElement.Escape(argument)).Append("</string>\n");
        }

        return $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
                <key>Label</key>
                <string>{SecurityElement.Escape(label)}</string>
                <key>ProgramArguments</key>
                <array>
            {programArguments.ToString().TrimEnd('\n')}
                </array>
                <key>RunAtLoad</key>
                <true/>
            </dict>
            </plist>

            """.ReplaceLineEndings("\n");
    }

    internal static string BuildWindowsCommand(string fileName, IReadOnlyList<string> arguments) =>
        string.Join(' ', new[] { fileName }.Concat(arguments).Select(argument => argument.Contains(' ') ? $"\"{argument}\"" : argument));

    /// <summary>Desktop Entry spec: quote arguments with reserved characters; escape ", `, $ and \ inside quotes.</summary>
    internal static string QuoteDesktopExecArgument(string argument)
    {
        if (argument.Length > 0 && argument.All(c => char.IsLetterOrDigit(c) || "/._-+=:,".Contains(c)))
        {
            return argument;
        }

        var escaped = new StringBuilder();
        foreach (var c in argument)
        {
            if (c is '"' or '`' or '$' or '\\')
            {
                escaped.Append('\\');
            }

            escaped.Append(c);
        }

        // In .desktop files a literal backslash must itself be escaped once more.
        return "\"" + escaped.ToString().Replace("\\", "\\\\") + "\"";
    }

    private static string EntryPath()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsMacOS())
        {
            return Path.Combine(home, "Library", "LaunchAgents", LaunchAgentLabel + ".plist");
        }

        var configHome = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        return Path.Combine(string.IsNullOrWhiteSpace(configHome) ? Path.Combine(home, ".config") : configHome, "autostart", Name + ".desktop");
    }

    [SupportedOSPlatform("windows")]
    private static string? ReadWindowsRunValue()
    {
        using var key = Registry.CurrentUser.OpenSubKey(WindowsRunKey);
        return key?.GetValue(Name) as string;
    }

    [SupportedOSPlatform("windows")]
    private static void WriteWindowsRunValue(string command)
    {
        using var key = Registry.CurrentUser.CreateSubKey(WindowsRunKey);
        key.SetValue(Name, command);
    }
}
