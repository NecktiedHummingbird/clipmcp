namespace ClipMcp.Tray;

/// <summary>
/// Menu toolkits treat some characters as mnemonic markers (the underlined access key).
/// Labels are user content (entry titles), so those characters must be escaped.
/// </summary>
public static class TrayLabels
{
    /// <summary>com.canonical.dbusmenu: "_" marks the access key, "__" is a literal underscore.</summary>
    public static string ForDBusMenu(string label) => label.Replace("_", "__");

    /// <summary>Win32 menus: "&amp;" marks the access key, "&amp;&amp;" is a literal ampersand.</summary>
    public static string ForWin32Menu(string label) => label.Replace("&", "&&");
}
