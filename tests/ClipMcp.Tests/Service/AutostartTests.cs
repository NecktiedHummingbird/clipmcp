using ClipMcp.Service;

namespace ClipMcp.Tests.Service;

public sealed class AutostartTests
{
    [Theory]
    [InlineData("/opt/clipmcp/clipmcp", "/opt/clipmcp/clipmcp")]
    [InlineData("--detached", "--detached")]
    [InlineData("/home/me/My Apps/clipmcp", "\"/home/me/My Apps/clipmcp\"")]
    [InlineData("a\"b$c", "\"a\\\\\"b\\\\$c\"")]
    public void Desktop_exec_arguments_are_quoted_per_spec(string argument, string expected) =>
        Assert.Equal(expected, Autostart.QuoteDesktopExecArgument(argument));

    [Fact]
    public void Desktop_entry_starts_the_detached_host()
    {
        var entry = Autostart.BuildDesktopEntry("/opt/clipmcp/clipmcp", ["host", "--detached"]);

        Assert.Contains("Exec=/opt/clipmcp/clipmcp host --detached\n", entry);
        Assert.Contains("[Desktop Entry]", entry);
    }

    [Fact]
    public void Launch_agent_lists_program_arguments_escaped()
    {
        var plist = Autostart.BuildLaunchAgentPlist("clipmcp.host", "/Apps/clip & mcp/clipmcp", ["host", "--detached"]);

        Assert.Contains("<string>/Apps/clip &amp; mcp/clipmcp</string>", plist);
        Assert.Contains("<string>--detached</string>", plist);
        Assert.Contains("<key>RunAtLoad</key>", plist);
        Assert.DoesNotContain("KeepAlive", plist); // quitting from the tray must stay quit
    }

    [Fact]
    public void Windows_command_quotes_paths_with_spaces() =>
        Assert.Equal("\"C:\\Program Files\\clipmcp\\clipmcp.exe\" host --detached",
            Autostart.BuildWindowsCommand(@"C:\Program Files\clipmcp\clipmcp.exe", ["host", "--detached"]));
}
