using ClipMcp.Model;
using ClipMcp.Tray;

namespace ClipMcp.Tests.Tray;

public sealed class TrayControllerTests
{
    [Fact]
    public void Menu_lists_recent_entries_between_open_and_quit()
    {
        var copied = new List<long>();
        ClipSummary Entry(long id, string title, bool pinned = false) => new()
        {
            Id = id, Title = title, Kind = ClipKind.Text, Preview = "", SizeBytes = 1,
            CreatedAt = DateTimeOffset.UnixEpoch, Pinned = pinned,
        };

        var menu = TrayController.BuildMenu([Entry(2, "second", pinned: true), Entry(1, "first")], () => { }, copied.Add, () => { });

        Assert.Equal(["Open history in browser", "-", "📌 second", "first", "-", "Quit"], menu.Select(item => item.Label));
        menu[3].OnClick!();
        Assert.Equal([1L], copied);
    }

    [Fact]
    public void Menu_shows_placeholder_for_empty_history()
    {
        var menu = TrayController.BuildMenu([], () => { }, _ => { }, () => { });

        Assert.Contains(menu, item => item.Label == "(history is empty)" && item.OnClick is null);
    }
}
