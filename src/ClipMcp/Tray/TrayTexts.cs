namespace ClipMcp.Tray;

/// <summary>The texts of the tray menu in one language.</summary>
public sealed record TrayTexts(string OpenHistory, string EmptyHistory, string StartAtLogin, string Quit)
{
    public static TrayTexts English { get; } = new("Open history in browser", "(history is empty)", "Start at login", "Quit");

    public static TrayTexts German { get; } = new("Verlauf im Browser öffnen", "(Verlauf ist leer)", "Beim Anmelden starten", "Beenden");

    /// <summary>Texts for "en" or "de"; English for anything else.</summary>
    public static TrayTexts For(string language) => language == "de" ? German : English;
}
