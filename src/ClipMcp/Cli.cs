using ClipMcp.Mcp;
using ClipMcp.Ui;

namespace ClipMcp;

/// <summary>Command-line entry: dispatches to the subcommands.</summary>
public static class Cli
{
    private const string Usage = """
        clipmcp – clipboard for AI agents, with history

        Usage:
          clipmcp serve              Run the MCP server on stdin/stdout (started by the agent).
          clipmcp ui [options]       Start the history UI and open it in the browser.
                --port <port>        Port on the loopback interface (default from config, 47821).
                --no-browser         Do not open the browser.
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

            case "ui":
                return await UiCommand.RunAsync(rest);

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
