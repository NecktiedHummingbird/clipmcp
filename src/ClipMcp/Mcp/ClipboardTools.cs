using System.ComponentModel;
using ClipMcp.Clipboard;
using ClipMcp.Core;
using ClipMcp.Model;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace ClipMcp.Mcp;

[McpServerToolType]
public sealed class ClipboardTools(ClipService service, SessionContext sessionContext)
{
    [McpServerTool(Name = "copy_to_clipboard", Title = "Copy to clipboard", Destructive = false, OpenWorld = false)]
    [Description("""
        Puts content on the user's system clipboard so they can paste it anywhere, and records it in the
        clipboard history. Provide exactly one kind of content: 'text'; or 'html' (optionally with 'text'
        as plain-text fallback); or a PNG image via 'imagePath' (preferred, saves tokens) or 'imageBase64'.
        Give a short, descriptive 'title' so the user can find the entry in the history later.
        """)]
    public async Task<CopyResult> CopyToClipboard(
        McpServer server,
        [Description("Plain text to copy. With 'html' it is the plain-text fallback.")] string? text = null,
        [Description("HTML to copy as rich text (e.g. for pasting into mail or office applications).")] string? html = null,
        [Description("Absolute path of a local PNG file to copy as image.")] string? imagePath = null,
        [Description("PNG image as base64 or data URL. Prefer 'imagePath' when the file exists locally.")] string? imageBase64 = null,
        [Description("Short title for the history (max. 60 characters). Generated from the content if omitted.")] string? title = null,
        [Description("Overrides the agent name shown in the history. Normally detected automatically.")] string? agent = null,
        [Description("Overrides the session shown in the history. Normally detected automatically.")] string? session = null,
        CancellationToken cancellationToken = default)
    {
        var request = new CopyRequest
        {
            Text = text,
            Html = html,
            ImagePath = imagePath,
            ImageBase64 = imageBase64,
            Title = title,
            Agent = string.IsNullOrWhiteSpace(agent) ? SessionContext.GetAgent(server) : agent,
            Session = string.IsNullOrWhiteSpace(session) ? sessionContext.SessionId : session,
            WorkingDirectory = sessionContext.WorkingDirectory,
        };

        var entry = await Run(() => service.CopyAsync(request, cancellationToken));
        return new CopyResult(entry.Id, entry.Title, entry.Kind, entry.SizeBytes,
            $"Copied to the clipboard as history entry {entry.Id}.");
    }

    [McpServerTool(Name = "list_history", Title = "List clipboard history", ReadOnly = true, OpenWorld = false)]
    [Description("Lists recent clipboard history entries (newest first) with id, title, kind, time, agent, session and a short preview.")]
    public HistoryResult ListHistory(
        [Description("Full-text search over title and content (word prefixes).")] string? query = null,
        [Description("Maximum number of entries (1-100).")] int limit = 20,
        [Description("Only entries copied in the current agent session.")] bool currentSessionOnly = false,
        [Description("Only entries of this agent.")] string? agent = null,
        [Description("Only pinned entries.")] bool pinnedOnly = false)
    {
        var entries = service.Store.List(new HistoryQuery
        {
            Search = query,
            Limit = Math.Clamp(limit, 1, 100),
            Session = currentSessionOnly ? sessionContext.SessionId : null,
            Agent = agent,
            PinnedOnly = pinnedOnly,
        });

        return new HistoryResult(entries, entries.Count);
    }

    [McpServerTool(Name = "restore_from_history", Title = "Copy history entry again", Destructive = false, OpenWorld = false)]
    [Description("Puts an existing clipboard history entry (by id, see list_history) on the clipboard again.")]
    public async Task<CopyResult> RestoreFromHistory(
        [Description("Id of the history entry.")] long id,
        CancellationToken cancellationToken = default)
    {
        var entry = await Run(() => service.RestoreAsync(id, cancellationToken))
            ?? throw new McpException($"History entry {id} does not exist.");

        return new CopyResult(entry.Id, entry.Title, entry.Kind, entry.SizeBytes,
            $"History entry {entry.Id} is on the clipboard again.");
    }

    /// <summary>Turns expected failures into tool errors whose message the agent can read.</summary>
    private static async Task<T> Run<T>(Func<Task<T>> action)
    {
        try
        {
            return await action();
        }
        catch (Exception ex) when (ex is InvalidCopyRequestException or ClipboardException)
        {
            throw new McpException(ex.Message, ex);
        }
    }
}
