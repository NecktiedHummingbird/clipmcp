using ModelContextProtocol.Server;

namespace ClipMcp.Mcp;

/// <summary>
/// Identifies who is copying. One MCP server process serves exactly one agent session,
/// so the session is fixed for the lifetime of the process.
/// </summary>
public sealed class SessionContext
{
    /// <summary>Set by Claude Code for its child processes, including MCP servers.</summary>
    public const string ClaudeCodeSessionVariable = "CLAUDE_CODE_SESSION_ID";

    public SessionContext()
        : this(Environment.GetEnvironmentVariable(ClaudeCodeSessionVariable), Environment.CurrentDirectory)
    {
    }

    internal SessionContext(string? sessionFromEnvironment, string workingDirectory)
    {
        SessionId = string.IsNullOrWhiteSpace(sessionFromEnvironment)
            ? Guid.NewGuid().ToString("N")
            : sessionFromEnvironment.Trim();
        WorkingDirectory = workingDirectory;
    }

    public string SessionId { get; }

    public string WorkingDirectory { get; }

    /// <summary>Agent name from the MCP handshake (clientInfo.name), e.g. "claude-code".</summary>
    public static string? GetAgent(McpServer server) => server.ClientInfo?.Name;
}
