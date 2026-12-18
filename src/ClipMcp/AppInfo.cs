using System.Reflection;

namespace ClipMcp;

public static class AppInfo
{
    public const string Name = "clipmcp";

    /// <summary>Product version without the "+commit" build metadata.</summary>
    public static string Version { get; } =
        (typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0")
        .Split('+')[0];
}
