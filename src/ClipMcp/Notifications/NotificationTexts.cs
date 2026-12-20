namespace ClipMcp.Notifications;

/// <summary>The texts of the copy notifications in one language. <c>{0}</c> is the agent or the count.</summary>
public sealed record NotificationTexts(string CopiedBy, string Copied, string CopiedMany, string OpenHistory)
{
    public static NotificationTexts English { get; } = new(
        "{0} copied", "Copied to the clipboard", "{0} entries copied", "Open history");

    public static NotificationTexts German { get; } = new(
        "{0} hat kopiert", "In die Zwischenablage kopiert", "{0} Einträge kopiert", "Verlauf öffnen");

    /// <summary>Texts for "en" or "de"; English for anything else.</summary>
    public static NotificationTexts For(string language) => language == "de" ? German : English;
}
