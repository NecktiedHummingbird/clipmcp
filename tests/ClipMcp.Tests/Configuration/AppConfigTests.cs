using ClipMcp.Configuration;

namespace ClipMcp.Tests.Configuration;

public sealed class AppConfigTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("clipmcp-test-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Defaults_are_used_without_file_or_environment()
    {
        var config = AppConfig.Load(Path.Combine(_dir, "missing.json"), _ => null);

        Assert.Equal(500, config.MaxEntries);
        Assert.Null(config.UiPort); // not configured: the host picks a port
    }

    [Fact]
    public void File_values_are_read_and_environment_wins()
    {
        var path = Path.Combine(_dir, "config.json");
        File.WriteAllText(path, """
            {
              // comments are allowed
              "maxEntries": 42,
              "uiPort": 50000,
            }
            """);

        var config = AppConfig.Load(path, name => name == "CLIPMCP_UI_PORT" ? "51000" : null);

        Assert.Equal(42, config.MaxEntries);
        Assert.Equal(51000, config.UiPort);
    }

    [Fact]
    public void Invalid_file_falls_back_to_defaults()
    {
        var path = Path.Combine(_dir, "config.json");
        File.WriteAllText(path, "{ not json");

        var config = AppConfig.Load(path, _ => null);

        Assert.Equal(500, config.MaxEntries);
    }

    [Fact]
    public void Saved_file_is_read_back_without_the_environment()
    {
        var path = Path.Combine(_dir, "config.json");
        var config = new AppConfig { MaxEntries = 7, MaxEntryBytes = 2048, UiPort = null, Language = "de" };

        AppConfig.Save(path, config);

        Assert.Equal(config, AppConfig.ReadFile(path));
        Assert.DoesNotContain("uiPort", File.ReadAllText(path)); // null = automatic, not written
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void Reports_which_settings_the_environment_overrides()
    {
        var environment = new Dictionary<string, string> { ["CLIPMCP_UI_PORT"] = "50000", ["CLIPMCP_LANGUAGE"] = "de_DE.UTF-8", ["CLIPMCP_MAX_ENTRIES"] = "nope" };

        var overridden = AppConfig.OverriddenByEnvironment(name => environment.GetValueOrDefault(name));
        var config = AppConfig.ApplyEnvironment(new AppConfig(), name => environment.GetValueOrDefault(name));

        Assert.Equal(["uiPort", "language"], overridden.Order(StringComparer.Ordinal).Reverse());
        Assert.Equal("de", config.Language);
        Assert.Equal(500, config.MaxEntries); // invalid values are ignored
    }

    [Theory]
    [InlineData("0", 0)]       // right away
    [InlineData("-1", -1)]     // never
    [InlineData("365", 365)]
    [InlineData("-2", 30)]     // invalid: the default stays
    [InlineData("soon", 30)]
    public void Empty_session_days_accept_zero_and_never_from_the_environment(string value, int expected)
    {
        var config = AppConfig.ApplyEnvironment(new AppConfig(), name => name == "CLIPMCP_EMPTY_SESSION_DAYS" ? value : null);

        Assert.Equal(expected, config.EmptySessionDays);
        Assert.Equal(expected != 30, AppConfig.OverriddenByEnvironment(name => name == "CLIPMCP_EMPTY_SESSION_DAYS" ? value : null).Contains("emptySessionDays"));
    }

    [Theory]
    [InlineData("0", false)]
    [InlineData("off", false)]
    [InlineData("TRUE", true)]
    [InlineData("maybe", true)] // invalid: the default stays
    public void Notifications_can_be_switched_by_the_environment(string value, bool expected)
    {
        var config = AppConfig.ApplyEnvironment(new AppConfig(), name => name == "CLIPMCP_NOTIFICATIONS" ? value : null);

        Assert.Equal(expected, config.Notifications);
    }

    [Theory]
    [InlineData(-1, null)]
    [InlineData(0, 0)]
    [InlineData(7, 7)]
    public void Empty_session_days_become_the_store_retention(int days, int? expectedDays) =>
        Assert.Equal(expectedDays is { } d ? TimeSpan.FromDays(d) : null, AppConfig.EmptySessionRetention(days));

    [Theory]
    [InlineData("de", "de")]
    [InlineData("de-AT", "de")]
    [InlineData("de_DE.UTF-8", "de")]
    [InlineData("EN-us", "en")]
    [InlineData("fr-FR", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Language_codes_are_normalized(string? value, string? expected) =>
        Assert.Equal(expected, AppConfig.NormalizeLanguage(value));
}
