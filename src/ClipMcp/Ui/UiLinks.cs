namespace ClipMcp.Ui;

/// <summary>Addresses of places in the history UI (read by the page from <c>location.hash</c>).</summary>
public static class UiLinks
{
    /// <summary>The history with this entry selected; the plain history without an id.</summary>
    public static Uri Entry(Uri uiUrl, long? id) => id is { } value ? new Uri(uiUrl, $"#entry={value}") : uiUrl;
}
