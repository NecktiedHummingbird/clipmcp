using ClipMcp.Clipboard;
using ClipMcp.Configuration;
using ClipMcp.Core;
using ClipMcp.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ClipMcp.Mcp;

/// <summary><c>clipmcp serve</c>: MCP server on stdin/stdout, one process per agent session.</summary>
public static class McpServerCommand
{
    private const string Instructions = """
        clipmcp puts content on the user's system clipboard and keeps a searchable history.
        Use copy_to_clipboard whenever the user asks you to copy something (code, a command, an answer,
        a formatted text or an image) so they can paste it elsewhere. Always give a meaningful title.
        """;

    public static async Task<int> RunAsync(string[] args)
    {
        var config = AppConfig.Load();

        // DisableDefaults: do not read appsettings.json etc. from the agent's working directory.
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true, Args = args });

        // stdout belongs to the MCP protocol; all logging goes to stderr.
        builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
        builder.Logging.SetMinimumLevel(LogLevel.Warning);

        builder.Services
            .AddSingleton(new HistoryStore(AppPaths.DatabasePath, config.MaxEntries))
            .AddSingleton(ClipboardFactory.Create())
            .AddSingleton(services => new ClipService(
                services.GetRequiredService<HistoryStore>(),
                services.GetRequiredService<IClipboard>(),
                config.MaxEntryBytes))
            .AddSingleton<SessionContext>();

        builder.Services
            .AddMcpServer(options =>
            {
                options.ServerInfo = new() { Name = AppInfo.Name, Version = AppInfo.Version, Title = "Clipboard with history" };
                options.ServerInstructions = Instructions;
            })
            .WithStdioServerTransport()
            .WithTools<ClipboardTools>(AppJsonContext.Default.Options);

        await builder.Build().RunAsync();
        return 0;
    }
}
