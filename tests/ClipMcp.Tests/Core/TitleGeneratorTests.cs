using ClipMcp.Core;

namespace ClipMcp.Tests.Core;

public sealed class TitleGeneratorTests
{
    [Theory]
    [InlineData("hello", "hello")]
    [InlineData("\n\n   first line  \nsecond", "first line")]
    [InlineData("a\t\tb", "a b")]
    [InlineData("   ", "(empty)")]
    public void FromText_uses_first_non_empty_line(string text, string expected) =>
        Assert.Equal(expected, TitleGenerator.FromText(text));

    [Fact]
    public void FromText_shortens_long_lines()
    {
        var title = TitleGenerator.FromText(new string('x', 200));

        Assert.Equal(TitleGenerator.MaxLength, title.Length);
        Assert.EndsWith("…", title);
    }

    [Fact]
    public void FromHtml_strips_tags_and_decodes_entities() =>
        Assert.Equal("Fish & Chips", TitleGenerator.FromHtml("<div><h1>Fish &amp; Chips</h1><p>more</p></div>"));

    [Fact]
    public void ForImage_prefers_file_name() =>
        Assert.Equal(("shot.png", "Image 3×4"), (TitleGenerator.ForImage("shot.png", 3, 4), TitleGenerator.ForImage(null, 3, 4)));
}
