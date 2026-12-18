using ClipMcp.Configuration;
using ClipMcp.Core;
using ClipMcp.Model;
using ClipMcp.Service;
using ClipMcp.Storage;
using ClipMcp.Tests.Core;
using ClipMcp.Ui;
using Microsoft.Data.Sqlite;

namespace ClipMcp.Tests.Service;

public sealed class SettingsServiceTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("clipmcp-test-").FullName;
    private readonly Dictionary<string, string> _environment = [];
    private readonly FakeAutostart _autostart = new();
    private readonly ClipService _service;
    private readonly SettingsService _settings;

    public SettingsServiceTests()
    {
        var options = new HostOptions
        {
            DatabasePath = Path.Combine(_dir, "history.db"),
            SocketPath = Path.Combine(_dir, "host.sock"),
            Port = 47821,
            UseIPv6 = false,
            ConfigPath = ConfigPath,
        };
        _service = new ClipService(new HistoryStore(options.DatabasePath, 500), new FakeClipboard(), 1000);
        _settings = new SettingsService(options, _service, _autostart, name => _environment.GetValueOrDefault(name));
    }

    private string ConfigPath => Path.Combine(_dir, "config.json");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Defaults_are_reported_without_a_config_file()
    {
        var settings = _settings.Get();

        Assert.Equal(500, settings.MaxEntries);
        Assert.Null(settings.UiPort);
        Assert.Null(settings.Language);
        Assert.Equal(47821, settings.CurrentPort);
        Assert.False(settings.RestartRequired);
        Assert.Empty(settings.SetByEnvironment);
    }

    [Fact]
    public void Update_saves_the_file_and_applies_limits_immediately()
    {
        for (var i = 0; i < 5; i++)
        {
            _service.Store.Add(new NewClip { Title = $"t{i}", Kind = ClipKind.Text, Text = $"t{i}" });
        }

        var changed = 0;
        _settings.Changed += () => changed++;

        var result = _settings.Update(new SettingsRequest(2, 128 * 1024, 50000, "de", Autostart: true));

        Assert.Equal(new AppConfig { MaxEntries = 2, MaxEntryBytes = 128 * 1024, UiPort = 50000, Language = "de" }, AppConfig.ReadFile(ConfigPath));
        Assert.Equal(2, _service.Store.List(new HistoryQuery()).Count); // pruned right away
        Assert.Equal(128 * 1024, _service.MaxEntryBytes);
        Assert.True(_autostart.IsEnabled);
        Assert.True(result.RestartRequired); // new port, still running on the old one
        Assert.Equal("de", _settings.Language);
        Assert.Equal(1, changed);
    }

    [Fact]
    public void Settings_set_by_the_environment_are_not_overwritten()
    {
        _environment["CLIPMCP_MAX_ENTRIES"] = "77";

        var result = _settings.Update(new SettingsRequest(3, 128 * 1024, null, null, Autostart: false));

        Assert.Equal(["maxEntries"], result.SetByEnvironment);
        Assert.Equal(77, result.MaxEntries);
        Assert.Equal(500, AppConfig.ReadFile(ConfigPath).MaxEntries); // file keeps its own value
        Assert.Equal(77, _service.Store.MaxEntries);
    }

    [Theory]
    [InlineData(0, 128 * 1024, null, null)]
    [InlineData(10, 1024, null, null)]
    [InlineData(10, 128 * 1024, 80, null)]
    [InlineData(10, 128 * 1024, null, "fr")]
    public void Invalid_values_are_rejected_without_saving(int maxEntries, long maxEntryBytes, int? port, string? language)
    {
        Assert.Throws<ArgumentException>(() =>
            _settings.Update(new SettingsRequest(maxEntries, maxEntryBytes, port, language, Autostart: false)));

        Assert.False(File.Exists(ConfigPath));
    }

    private sealed class FakeAutostart : IAutostartSwitch
    {
        public bool IsEnabled { get; private set; }

        public void Set(bool enabled) => IsEnabled = enabled;
    }
}
