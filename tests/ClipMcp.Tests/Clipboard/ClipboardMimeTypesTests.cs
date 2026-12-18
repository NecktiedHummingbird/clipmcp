using ClipMcp.Clipboard;

namespace ClipMcp.Tests.Clipboard;

public sealed class ClipboardMimeTypesTests
{
    [Fact]
    public void Text_is_offered_under_all_common_names()
    {
        var offers = ClipboardMimeTypes.For(new ClipboardPayload(Text: "hi"));

        Assert.Equal(ClipboardMimeTypes.Text, offers.Select(o => o.Key));
        Assert.All(offers, o => Assert.Equal("hi"u8.ToArray(), o.Value));
    }

    [Fact]
    public void Html_comes_first_with_text_fallback()
    {
        var offers = ClipboardMimeTypes.For(new ClipboardPayload(Text: "x", Html: "<b>x</b>"));

        Assert.Equal("text/html", offers[0].Key);
        Assert.Equal(1 + ClipboardMimeTypes.Text.Count, offers.Count);
    }

    [Fact]
    public void Png_is_offered_alone()
    {
        var offers = ClipboardMimeTypes.For(new ClipboardPayload(Png: [1, 2]));

        Assert.Equal("image/png", Assert.Single(offers).Key);
    }

    [Fact]
    public void Empty_payload_is_rejected() =>
        Assert.Throws<ArgumentException>(() => ClipboardMimeTypes.For(new ClipboardPayload()));
}
