using System.ComponentModel;
using ClipMcp.Core;
using ClipMcp.Service;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace ClipMcp.Mcp;

/// <summary>
/// MCP tools of a satellite. All work happens in the host; these methods forward the calls
/// over the host's socket and turn failures into messages the agent can act on.
/// </summary>
[McpServerToolType]
public sealed class ClipboardTools(HostClient host, SessionContext sessionContext)
{
    internal const string HostNotRunningMessage =
        "The clipmcp host is not running, so the clipboard cannot be used. " +
        "Ask the user whether it should be started. Only if they agree, call start_host and then try again.";

    [McpServerTool(Name = "copy_to_clipboard", Title = "Copy to clipboard", Destructive = false, OpenWorld = false)]
    [Description("""
        Puts content on the user's system clipboard so they can paste it anywhere, and records it in the
        clipboard history. Provide exactly one kind of content: 'text'; or 'html' (optionally with 'text'
        as plain-text fallback); or a PNG image via 'imagePath' (preferred, saves tokens) or 'imageBase64'.
        Give a short, descriptive 'title' so the user can find the entry in the history later.
        On the first copy of a session, also give 'sessionName': a few words naming what the session
        is about (e.g. "clipmcp tray icon"); it is kept for the session, so later calls can omit it.
        """)]
    public async Task<CopyResult> CopyToClipboard(
        McpServer server,
        [Description("Plain text to copy. With 'html' it is the plain-text fallback.")] string? text = null,
        [Description("HTML to copy as rich text (e.g. for pasting into mail or office applications).")] string? html = null,
        [Description("Path of a local PNG file to copy as image.")] string? imagePath = null,
        [Description("PNG image as base64 or data URL. Prefer 'imagePath' when the file exists locally.")] string? imageBase64 = null,
        [Description("Short title for the history (max. 60 characters). Generated from the content if omitted.")] string? title = null,
        [Description("Overrides the agent name shown in the history. Normally detected automatically.")] string? agent = null,
        [Description("Overrides the session shown in the history. Normally detected automatically.")] string? session = null,
        [Description("Readable name of the current session (a few words about its topic, max. 60 characters). Kept for later copies; give it again only to change it.")] string? sessionName = null,
        CancellationToken cancellationToken = default)
    {
        var request = new CopyRequest
        {
            Text = text,
            Html = html,
            // The host runs in another directory: resolve relative paths here.
            ImagePath = string.IsNullOrWhiteSpace(imagePath) ? null : Path.GetFullPath(imagePath, sessionContext.WorkingDirectory),
            ImageBase64 = imageBase64,
            Title = title,
            Agent = string.IsNullOrWhiteSpace(agent) ? SessionContext.GetAgent(server) : agent,
            Session = string.IsNullOrWhiteSpace(session) ? sessionContext.SessionId : session,
            SessionName = string.IsNullOrWhiteSpace(sessionName) ? null : sessionName,
            WorkingDirectory = sessionContext.WorkingDirectory,
        };

        var entry = await CallHost(() => host.CopyAsync(request, cancellationToken));
        return new CopyResult(entry.Id, entry.Title, entry.Kind, entry.SizeBytes,
            $"Copied to the clipboard as history entry {entry.Id}.");
    }

    [McpServerTool(Name = "list_history", Title = "List clipboard history", ReadOnly = true, OpenWorld = false)]
    [Description("Lists recent clipboard history entries (newest first) with id, title, kind, time, agent, session (id and name) and a short preview.")]
    public async Task<HistoryResult> ListHistory(
        [Description("Full-text search over title and content (word prefixes), also matches session names.")] string? query = null,
        [Description("Maximum number of entries (1-100).")] int limit = 20,
        [Description("Only entries copied in the current agent session.")] bool currentSessionOnly = false,
        [Description("Only entries of this agent.")] string? agent = null,
        [Description("Only pinned entries.")] bool pinnedOnly = false,
        CancellationToken cancellationToken = default)
    {
        var entries = await CallHost(() => host.ListAsync(
            query, Math.Clamp(limit, 1, 100), currentSessionOnly ? sessionContext.SessionId : null, agent, pinnedOnly, cancellationToken));
        return new HistoryResult(entries, entries.Count);
    }

    [McpServerTool(Name = "restore_from_history", Title = "Copy history entry again", Destructive = false, OpenWorld = false)]
    [Description("Puts an existing clipboard history entry (by id, see list_history) on the clipboard again.")]
    public async Task<CopyResult> RestoreFromHistory(
        [Description("Id of the history entry.")] long id,
        CancellationToken cancellationToken = default)
    {
        var entry = await CallHost(() => host.RestoreAsync(id, cancellationToken));
        return new CopyResult(entry.Id, entry.Title, entry.Kind, entry.SizeBytes,
            $"History entry {entry.Id} is on the clipboard again.");
    }

    [McpServerTool(Name = "start_host", Title = "Start the clipboard host", Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("""
        Starts the clipmcp host, the background service that owns the clipboard and keeps the history.
        Only call this after the user has explicitly agreed to start it (for example after another tool
        reported that the host is not running). Does nothing if it is already running.
        """)]
    public async Task<string> StartHost(CancellationToken cancellationToken = default)
    {
        if (await host.TryGetInfoAsync(cancellationToken) is { } running)
        {
            return $"The clipmcp host is already running (history: {running.UiUrl}).";
        }

        try
        {
            var info = await HostLauncher.EnsureRunningAsync(host, cancellationToken);
            return $"The clipmcp host is running now (history: {info.UiUrl}). You can retry the clipboard operation.";
        }
        catch (Exception ex) when (ex is TimeoutException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            throw new McpException("Could not start the clipmcp host: " + ex.Message, ex);
        }
    }

    /// <summary>Turns expected failures into tool errors whose message the agent can read.</summary>
    private static async Task<T> CallHost<T>(Func<Task<T>> call)
    {
        try
        {
            return await call();
        }
        catch (HostNotRunningException ex)
        {
            throw new McpException(HostNotRunningMessage, ex);
        }
        catch (HostRequestException ex)
        {
            throw new McpException(ex.Message, ex);
        }
    }
}
