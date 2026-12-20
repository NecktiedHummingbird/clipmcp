using ClipMcp.Ui;

namespace ClipMcp.Tests.Ui;

public sealed class UiLinksTests
{
    [Fact]
    public void Entry_links_select_the_entry_in_the_history() =>
        Assert.Equal("http://[::1]:47821/#entry=42", UiLinks.Entry(new Uri("http://[::1]:47821/"), 42).ToString());

    [Fact]
    public void Without_an_entry_the_link_is_the_history() =>
        Assert.Equal("http://127.0.0.1:47821/", UiLinks.Entry(new Uri("http://127.0.0.1:47821/"), null).ToString());
}
