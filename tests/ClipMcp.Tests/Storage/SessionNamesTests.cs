using ClipMcp.Storage;

namespace ClipMcp.Tests.Storage;

public sealed class SessionNamesTests
{
    private static readonly DateTimeOffset Time = new(2026, 12, 18, 9, 52, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("/home/u/repos/clipboard-mcp", "clipboard-mcp · 2026-12-18 09:52")]
    [InlineData("/home/u/repos/clipboard-mcp/", "clipboard-mcp · 2026-12-18 09:52")]
    [InlineData(@"C:\work\app", "app · 2026-12-18 09:52")]
    [InlineData(null, "2026-12-18 09:52")]
    [InlineData("/", "2026-12-18 09:52")]
    public void Automatic_name_is_folder_and_local_time(string? workingDirectory, string expected) =>
        Assert.Equal(expected, SessionNames.Automatic(workingDirectory, Time, TimeZoneInfo.Utc));

    [Fact]
    public void Names_are_single_lines_of_limited_length()
    {
        Assert.Equal("a b", SessionNames.Normalize("  a\n\t b "));
        var longName = SessionNames.Normalize(new string('x', 100));
        Assert.Equal(SessionNames.MaxLength, longName.Length);
        Assert.EndsWith("…", longName);
    }
}
