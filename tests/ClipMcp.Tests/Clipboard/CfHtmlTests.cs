using System.Text;
using System.Text.RegularExpressions;
using ClipMcp.Clipboard;

namespace ClipMcp.Tests.Clipboard;

public sealed partial class CfHtmlTests
{
    [Theory]
    [InlineData("<b>bold</b>")]
    [InlineData("<p>Umlaute: äöü – 🎉</p>")]
    [InlineData("")]
    public void Offsets_point_at_document_and_fragment(string fragment)
    {
        var bytes = CfHtml.Build(fragment);

        var text = Encoding.UTF8.GetString(bytes);
        int Read(string name) => int.Parse(Regex.Match(text, name + @":(\d{10})").Groups[1].Value);

        var startHtml = Read("StartHTML");
        var endHtml = Read("EndHTML");
        var startFragment = Read("StartFragment");
        var endFragment = Read("EndFragment");

        Assert.Equal(bytes.Length, endHtml);
        Assert.StartsWith("<html>", Encoding.UTF8.GetString(bytes, startHtml, endHtml - startHtml));
        Assert.Equal(fragment, Encoding.UTF8.GetString(bytes, startFragment, endFragment - startFragment));
    }
}
