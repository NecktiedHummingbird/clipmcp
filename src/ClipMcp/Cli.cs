using ClipMcp.Mcp;
using ClipMcp.Service;

namespace ClipMcp;

/// <summary>Command-line entry: dispatches to the subcommands.</summary>
public static class Cli
{
    private const string Usage = """
        clipmcp – clipboard for AI agents, with history

        Usage:
          clipmcp host [options]     Run the host: owns the clipboard, keeps the history, serves the UI.
                --port <port>        Fixed UI port on the loopback interface. Default: 47821, or any
                                     free port if that one is taken.
                --open               Open the history UI in the browser.
          clipmcp ui                 Open the history UI (starts the host if it is not running).
          clipmcp status             Show whether the host is running.
          clipmcp stop               Stop the host.
          clipmcp autostart on|off   Start the host when you log in (or not); "status" shows the setting.
          clipmcp serve              MCP server on stdin/stdout, started by the agent. Needs the host.
          clipmcp --version          Print the version.

        Data directory: {0}
        """;

    public static async Task<int> RunAsync(string[] args)
    {
        var command = args.Length > 0 ? args[0] : "--help";
        var rest = args.Skip(1).ToArray();

        switch (command)
        {
            case "serve":
                return await McpServerCommand.RunAsync(rest);

            case "host":
                return await HostCommand.RunAsync(rest);

            case "ui":
                return await ControlCommands.OpenUiAsync();

            case "status":
                return await ControlCommands.StatusAsync();

            case "stop":
                return await ControlCommands.StopAsync();

            case "autostart":
                return ControlCommands.Autostart(rest);

            case "--version" or "-v" or "version":
                Console.WriteLine(AppInfo.Version);
                return 0;

            case "--help" or "-h" or "help":
                Console.WriteLine(string.Format(Usage, Configuration.AppPaths.DataDirectory));
                return 0;

            default:
                Console.Error.WriteLine($"Unknown command '{command}'.");
                Console.Error.WriteLine(string.Format(Usage, Configuration.AppPaths.DataDirectory));
                return 2;
        }
    }
}
