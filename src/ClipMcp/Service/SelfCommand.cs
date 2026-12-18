namespace ClipMcp.Service;

/// <summary>How to start this program again (for the background host and the autostart entry).</summary>
public static class SelfCommand
{
    /// <summary>
    /// The published binary is started directly. During development the program runs as
    /// <c>dotnet clipmcp.dll</c>, so the dll has to be passed to dotnet.
    /// </summary>
    public static (string FileName, IReadOnlyList<string> Arguments) Create(params string[] arguments)
    {
        var processPath = Environment.ProcessPath ?? throw new InvalidOperationException("Cannot determine the clipmcp executable.");
        var isDotnetHost = Path.GetFileNameWithoutExtension(processPath).Equals("dotnet", StringComparison.OrdinalIgnoreCase);

        return isDotnetHost
            ? (processPath, [Path.Combine(AppContext.BaseDirectory, AppInfo.Name + ".dll"), .. arguments])
            : (processPath, arguments);
    }
}
