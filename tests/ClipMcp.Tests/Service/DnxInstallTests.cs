using ClipMcp.Service;

namespace ClipMcp.Tests.Service;

public sealed class DnxInstallTests
{
    [Theory]
    [InlineData("/home/u/.nuget/packages/necktiedhummingbird.clipmcp.linux-x64/0.3.0/tools/any/linux-x64/clipmcp", true)]
    [InlineData(@"C:\Users\u\.nuget\packages\necktiedhummingbird.clipmcp.win-x64\0.3.0\tools\any\win-x64\clipmcp.exe", true)]
    [InlineData("/custom/cache/NecktiedHummingbird.clipmcp/0.3.0/tools/net11.0/any/clipmcp", true)]
    [InlineData("/home/u/.local/opt/clipmcp/clipmcp", false)]
    [InlineData(@"C:\Users\u\AppData\Local\Microsoft\WinGet\Packages\NecktiedHummingbird.clipmcp_Microsoft.Winget.Source_8wekyb3d8bbwe\clipmcp.exe", false)]
    public void Recognises_the_nuget_package_cache(string path, bool expected) =>
        Assert.Equal(expected, DnxInstall.IsPackageCachePath(path));

    [Fact]
    public void Finds_dotnet_on_the_path_without_resolving_links()
    {
        var existing = new HashSet<string> { "/usr/bin/dotnet", "/usr/local/bin/dotnet" };

        Assert.Equal("/usr/bin/dotnet", DnxInstall.FindDotnet("/home/u/bin:/usr/bin:/usr/local/bin", windows: false, existing.Contains));
        Assert.Null(DnxInstall.FindDotnet("/home/u/bin", windows: false, existing.Contains));
        Assert.Null(DnxInstall.FindDotnet(null, windows: false, existing.Contains));
    }

    [Fact]
    public void Finds_dotnet_exe_on_a_windows_path()
    {
        var existing = new HashSet<string> { @"C:\Program Files\dotnet" + Path.DirectorySeparatorChar + "dotnet.exe" };

        Assert.Equal(existing.Single(), DnxInstall.FindDotnet(@"C:\Windows;""C:\Program Files\dotnet""", windows: true, existing.Contains));
    }

    [Fact]
    public void Login_entry_runs_the_newest_version_through_dnx() =>
        Assert.Equal(["dnx", "NecktiedHummingbird.clipmcp", "--yes", "--", "host", "--detached"], DnxInstall.DnxArguments("host", "--detached"));
}
