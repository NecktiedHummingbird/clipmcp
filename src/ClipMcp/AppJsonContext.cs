using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClipMcp.Configuration;
using ClipMcp.Mcp;
using ClipMcp.Model;
using ClipMcp.Ui;

namespace ClipMcp;

/// <summary>
/// Source-generated JSON metadata. Required for Native AOT (no reflection-based serialization).
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true,
    ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip,
    AllowTrailingCommas = true)]
[JsonSerializable(typeof(AppConfig))]
[JsonSerializable(typeof(CopyResult))]
[JsonSerializable(typeof(HistoryResult))]
[JsonSerializable(typeof(ClipEntry))]
[JsonSerializable(typeof(ClipSummary))]
[JsonSerializable(typeof(InfoResponse))]
[JsonSerializable(typeof(ClipMcp.Core.CopyRequest))]
[JsonSerializable(typeof(EntriesResponse))]
[JsonSerializable(typeof(FacetsResponse))]
[JsonSerializable(typeof(PinRequest))]
[JsonSerializable(typeof(ErrorResponse))]
[JsonSerializable(typeof(DeleteAllResponse))]
[JsonSerializable(typeof(DeleteEntriesRequest))]
[JsonSerializable(typeof(PinEntriesRequest))]
[JsonSerializable(typeof(ChangedResponse))]
[JsonSerializable(typeof(SettingsResponse))]
[JsonSerializable(typeof(SettingsRequest))]
[JsonSerializable(typeof(RenameSessionRequest))]
[JsonSerializable(typeof(long))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(string))]
internal sealed partial class AppJsonContext : JsonSerializerContext
{
    /// <summary>
    /// For MCP tool results: umlauts, emoji etc. stay readable instead of becoming \u00FC escapes,
    /// which saves the agent tokens. The default (strict) encoder stays in use for the web UI,
    /// where escaping HTML-sensitive characters matters.
    /// </summary>
    // Lazy: a static initializer would run before the generated Default instance exists.
    public static JsonSerializerOptions McpOptions => LazyMcpOptions.Value;

    private static readonly Lazy<JsonSerializerOptions> LazyMcpOptions = new(CreateMcpOptions);

    private static JsonSerializerOptions CreateMcpOptions()
    {
        var options = new JsonSerializerOptions(Default.Options) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        options.MakeReadOnly();
        return options;
    }
}
