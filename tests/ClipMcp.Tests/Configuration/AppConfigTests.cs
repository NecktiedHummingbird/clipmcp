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
}
