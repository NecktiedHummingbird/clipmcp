namespace ClipMcp.Tray;

/// <summary>The texts of the tray menu in one language.</summary>
/// <param name="Tooltip">Shown below the app name when hovering the icon.</param>
public sealed record TrayTexts(string OpenHistory, string EmptyHistory, string StartAtLogin, string Quit, string Tooltip)
{
    public static TrayTexts English { get; } = new(
        "Open history in browser", "(history is empty)", "Start at login", "Quit", "Clipboard history for AI agents");

    public static TrayTexts German { get; } = new(
        "Verlauf im Browser öffnen", "(Verlauf ist leer)", "Beim Anmelden starten", "Beenden", "Zwischenablage-Verlauf für KI-Agents");

    /// <summary>Texts for "en" or "de"; English for anything else.</summary>
    public static TrayTexts For(string language) => language == "de" ? German : English;
}
