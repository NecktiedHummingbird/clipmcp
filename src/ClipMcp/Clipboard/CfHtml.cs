using System.Globalization;
using System.Text;

namespace ClipMcp.Clipboard;

/// <summary>
/// Builds the Windows "HTML Format" clipboard data: a header with byte offsets
/// (into the UTF-8 encoded data) followed by the HTML document.
/// See https://learn.microsoft.com/windows/win32/dataxchg/html-clipboard-format
/// </summary>
public static class CfHtml
{
    private const string Header =
        "Version:0.9\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";

    private const string Prefix = "<html><body>\r\n<!--StartFragment-->";
    private const string Suffix = "<!--EndFragment-->\r\n</body></html>";

    public static byte[] Build(string htmlFragment)
    {
        // The header has a fixed length because every number is padded to 10 digits.
        var headerLength = Encoding.UTF8.GetByteCount(Format(0, 0, 0, 0));
        var startHtml = headerLength;
        var startFragment = startHtml + Encoding.UTF8.GetByteCount(Prefix);
        var endFragment = startFragment + Encoding.UTF8.GetByteCount(htmlFragment);
        var endHtml = endFragment + Encoding.UTF8.GetByteCount(Suffix);

        return Encoding.UTF8.GetBytes(Format(startHtml, endHtml, startFragment, endFragment) + Prefix + htmlFragment + Suffix);
    }

    private static string Format(int startHtml, int endHtml, int startFragment, int endFragment) =>
        string.Format(CultureInfo.InvariantCulture, Header, startHtml, endHtml, startFragment, endFragment);
}
