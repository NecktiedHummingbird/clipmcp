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
[JsonSerializable(typeof(long))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(string))]
internal sealed partial class AppJsonContext : JsonSerializerContext;
