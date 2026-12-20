using ClipMcp.Clipboard;
using ClipMcp.Core;
using ClipMcp.Model;
using ClipMcp.Storage;
using ClipMcp.Tests.Imaging;
using Microsoft.Data.Sqlite;

namespace ClipMcp.Tests.Core;

public sealed class ClipServiceTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("clipmcp-test-").FullName;
    private readonly FakeClipboard _clipboard = new();
    private readonly ClipService _service;
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    public ClipServiceTests()
    {
        _service = new ClipService(new HistoryStore(Path.Combine(_dir, "h.db"), 100), _clipboard, maxEntryBytes: 1000);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public async Task Copies_text_and_records_metadata()
    {
        var entry = await _service.CopyAsync(new CopyRequest { Text = "hello\nworld", Agent = "a", Session = "s", SessionName = "Topic" }, _ct);

        Assert.Equal("hello\nworld", Assert.Single(_clipboard.Calls).Text);
        Assert.Equal(ClipKind.Text, entry.Kind);
        Assert.Equal("hello", entry.Title);
        Assert.Equal(("a", "s", "Topic"), (entry.Agent, entry.Session, entry.SessionName));
    }

    [Fact]
    public async Task Copied_is_raised_for_new_content_but_not_for_restores()
    {
        var copied = new List<long>();
        _service.Copied += entry => copied.Add(entry.Id);

        var entry = await _service.CopyAsync(new CopyRequest { Text = "x" }, _ct);
        await _service.RestoreAsync(entry.Id, _ct);

        Assert.Equal([entry.Id], copied);
    }

    [Fact]
    public async Task Copies_html_with_plain_text_fallback()
    {
        var entry = await _service.CopyAsync(new CopyRequest { Html = "<b>x</b>", Text = "x", Title = "My title" }, _ct);

        var call = Assert.Single(_clipboard.Calls);
        Assert.Equal(("<b>x</b>", "x"), (call.Html, call.Text));
        Assert.Equal(ClipKind.Html, entry.Kind);
        Assert.Equal("My title", entry.Title);
    }

    [Fact]
    public async Task Copies_image_from_base64_data_url_and_file()
    {
        var png = TestPng.Create(2, 3, colorType: 0, new byte[6]);

        var fromBase64 = await _service.CopyAsync(new CopyRequest { ImageBase64 = "data:image/png;base64," + Convert.ToBase64String(png) }, _ct);
        Assert.Equal((2, 3), (fromBase64.ImageWidth, fromBase64.ImageHeight));
        Assert.Equal("Image 2×3", fromBase64.Title);

        var path = Path.Combine(_dir, "pic.png");
        await File.WriteAllBytesAsync(path, png, _ct);
        var fromFile = await _service.CopyAsync(new CopyRequest { ImagePath = path }, _ct);
        Assert.Equal("pic.png", fromFile.Title);

        Assert.All(_clipboard.Calls, call => Assert.Equal(png, call.Png));
    }

    [Theory]
    [InlineData(null, null, null, null)]
    [InlineData("text", null, "x.png", null)]
    [InlineData(null, null, "a.png", "AAAA")]
    [InlineData(null, null, null, "not base64!")]
    [InlineData(null, null, null, "R0lGODlh")] // valid base64, but a GIF header
    [InlineData(null, null, "/does/not/exist.png", null)]
    public async Task Rejects_invalid_requests(string? text, string? html, string? imagePath, string? imageBase64)
    {
        var request = new CopyRequest { Text = text, Html = html, ImagePath = imagePath, ImageBase64 = imageBase64 };

        await Assert.ThrowsAsync<InvalidCopyRequestException>(() => _service.CopyAsync(request, _ct));
        Assert.Empty(_clipboard.Calls);
    }

    [Fact]
    public async Task Rejects_content_over_the_size_limit()
    {
        await Assert.ThrowsAsync<InvalidCopyRequestException>(() => _service.CopyAsync(new CopyRequest { Text = new string('x', 2000) }, _ct));
    }

    [Fact]
    public async Task Failed_clipboard_write_is_not_recorded()
    {
        _clipboard.Fail = true;

        await Assert.ThrowsAsync<ClipboardException>(() => _service.CopyAsync(new CopyRequest { Text = "x" }, _ct));

        Assert.Empty(_service.Store.List(new HistoryQuery()));
    }

    [Fact]
    public async Task Restore_puts_the_entry_back_without_a_new_history_entry()
    {
        var png = TestPng.Create(1, 1, colorType: 0, [0]);
        var image = await _service.CopyAsync(new CopyRequest { ImageBase64 = Convert.ToBase64String(png) }, _ct);
        var html = await _service.CopyAsync(new CopyRequest { Html = "<i>y</i>", Text = "y" }, _ct);
        _clipboard.Calls.Clear();

        var restoredImage = await _service.RestoreAsync(image.Id, _ct);
        var restoredHtml = await _service.RestoreAsync(html.Id, _ct);

        Assert.Equal(png, _clipboard.Calls[0].Png);
        Assert.Equal(("<i>y</i>", "y"), (_clipboard.Calls[1].Html, _clipboard.Calls[1].Text));
        Assert.Equal(2, _service.Store.List(new HistoryQuery()).Count);
        Assert.Null(await _service.RestoreAsync(9999, _ct));
    }
}
