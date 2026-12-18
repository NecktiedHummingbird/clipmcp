namespace ClipMcp.Model;

/// <summary>What kind of content an entry holds. Stored as integer in SQLite.</summary>
public enum ClipKind
{
    Text = 0,
    Html = 1,
    Image = 2,
}
