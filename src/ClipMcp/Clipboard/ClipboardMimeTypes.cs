using System.Text;

namespace ClipMcp.Clipboard;

/// <summary>MIME types offered on Linux for a payload, richest format first.</summary>
public static class ClipboardMimeTypes
{
    /// <summary>The usual names for UTF-8 text; older (X11-era) applications ask for the upper-case ones.</summary>
    public static readonly IReadOnlyList<string> Text = ["text/plain;charset=utf-8", "text/plain", "UTF8_STRING", "STRING", "TEXT"];

    public const string Html = "text/html";
    public const string Png = "image/png";

    public static IReadOnlyList<KeyValuePair<string, byte[]>> For(ClipboardPayload payload)
    {
        var offers = new List<KeyValuePair<string, byte[]>>();

        if (payload.Png is { } png)
        {
            offers.Add(new(Png, png));
            return offers;
        }

        if (payload.Html is { } html)
        {
            offers.Add(new(Html, Encoding.UTF8.GetBytes(html)));
        }

        if (payload.Text is { } text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            offers.AddRange(Text.Select(mime => new KeyValuePair<string, byte[]>(mime, bytes)));
        }

        return offers.Count > 0 ? offers : throw new ArgumentException("The payload is empty.", nameof(payload));
    }
}
