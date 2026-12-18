using System.Text.Json;
using ClipMcp.Mcp;
using ClipMcp.Model;

namespace ClipMcp.Tests.Mcp;

public sealed class McpJsonTests
{
    [Fact]
    public void Tool_results_keep_non_ascii_characters_readable()
    {
        var json = JsonSerializer.Serialize(new CopyResult(1, "Host-Status prüfen – Größe ½", ClipKind.Text, 3, "ok"), AppJsonContext.McpOptions);

        Assert.Contains("Host-Status prüfen – Größe ½", json);
        Assert.Contains("\"kind\":\"Text\"", json); // source-generated settings still apply
    }

    [Fact]
    public void Emoji_are_still_escaped_by_System_Text_Json()
    {
        // Known limitation: even the relaxed encoder escapes characters outside the BMP (surrogate pairs).
        var json = JsonSerializer.Serialize("🎉", AppJsonContext.McpOptions);

        Assert.Equal("\"\\uD83C\\uDF89\"", json);
    }

    [Fact]
    public void Default_options_stay_strict()
    {
        var json = JsonSerializer.Serialize("<b>ü</b>", AppJsonContext.Default.String);

        Assert.DoesNotContain("<", json);
    }
}
