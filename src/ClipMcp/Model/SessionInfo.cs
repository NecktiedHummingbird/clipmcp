namespace ClipMcp.Model;

/// <summary>A session for the filter drop-down.</summary>
/// <param name="Id">The technical id (e.g. Claude Code's session id).</param>
/// <param name="Name">Readable name: the user's, the agent's or the automatic one.</param>
/// <param name="Renamed">True if the user named it, so the UI can offer to reset the name.</param>
public sealed record SessionInfo(string Id, string? Name, bool Renamed);
