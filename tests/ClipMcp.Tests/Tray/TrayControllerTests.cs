using ClipMcp.Model;
using ClipMcp.Tray;

namespace ClipMcp.Tests.Tray;

public sealed class TrayControllerTests
{
    private static ClipSummary Entry(long id, string title, bool pinned = false) => new()
    {
        Id = id, Title = title, Kind = ClipKind.Text, Preview = "", SizeBytes = 1,
        CreatedAt = DateTimeOffset.UnixEpoch, LastUsedAt = DateTimeOffset.UnixEpoch, Pinned = pinned,
    };

    private static TrayActions Actions(
        Action<long>? copy = null, bool autostart = false, Action<bool>? setAutostart = null) =>
        new(() => TrayTexts.English, () => { }, copy ?? (_ => { }), () => autostart, setAutostart ?? (_ => { }), () => { });

    [Fact]
    public void Menu_lists_recent_entries_between_open_and_the_settings()
    {
        var copied = new List<long>();

        var menu = TrayController.BuildMenu([Entry(2, "second", pinned: true), Entry(1, "first")], Actions(copied.Add));

        Assert.Equal(
            ["Open history in browser", "-", "📌 second", "first", "-", "Start at login", "Quit"],
            menu.Select(item => item.Label));
        menu[3].OnClick!();
        Assert.Equal([1L], copied);
    }

    [Fact]
    public void Menu_uses_the_texts_of_the_language()
    {
        var actions = Actions() with { Texts = () => TrayTexts.For("de") };

        var menu = TrayController.BuildMenu([], actions);

        Assert.Equal(
            ["Verlauf im Browser öffnen", "-", "(Verlauf ist leer)", "-", "Beim Anmelden starten", "Beenden"],
            menu.Select(item => item.Label));
        Assert.Equal("Zwischenablage-Verlauf für KI-Agents", TrayTexts.For("de").Tooltip);
        Assert.Equal(TrayTexts.English, TrayTexts.For("fr")); // English is the fallback
    }

    [Fact]
    public void Menu_shows_placeholder_for_empty_history()
    {
        var menu = TrayController.BuildMenu([], Actions());

        Assert.Contains(menu, item => item.Label == "(history is empty)" && !item.IsEnabled);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Autostart_entry_shows_the_state_and_toggles_it(bool enabled)
    {
        bool? requested = null;

        var item = TrayController.BuildMenu([], Actions(autostart: enabled, setAutostart: value => requested = value))
            .Single(item => item.Label == "Start at login");

        Assert.Equal(enabled, item.IsChecked);
        item.OnClick!();
        Assert.Equal(!enabled, requested);
    }

    [Fact]
    public void Long_and_multi_line_titles_are_shortened_to_one_line()
    {
        var menu = TrayController.BuildMenu([Entry(1, "line one\nline two " + new string('x', 80))], Actions());

        var label = menu[2].Label;
        Assert.DoesNotContain('\n', label);
        Assert.Equal(50, label.Length);
        Assert.EndsWith("…", label);
    }
}
