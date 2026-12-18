using ClipMcp.Tray;

namespace ClipMcp.Tests.Tray;

public sealed class TrayLabelsTests
{
    [Fact]
    public void Underscores_are_literal_in_dbusmenu_labels() =>
        Assert.Equal("my__file.txt & co", TrayLabels.ForDBusMenu("my_file.txt & co"));

    [Fact]
    public void Ampersands_are_literal_in_win32_menu_labels() =>
        Assert.Equal("Tom && Jerry_1", TrayLabels.ForWin32Menu("Tom & Jerry_1"));
}
