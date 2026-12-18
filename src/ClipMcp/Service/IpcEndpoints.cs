using ClipMcp.Clipboard;
using ClipMcp.Configuration;
using ClipMcp.Core;
using ClipMcp.Model;
using ClipMcp.Ui;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;

namespace ClipMcp.Service;

/// <summary>
/// API for the MCP satellites (<c>clipmcp serve</c>), only reachable over the host's Unix socket.
/// Versioned, so a satellite and a host from different releases notice the mismatch.
/// </summary>
public static class IpcEndpoints
{
    public const string Prefix = "/ipc";
    public const string Version = "v1";

    public static void Map(IEndpointRouteBuilder app)
    {
        var ipc = app.MapGroup($"{Prefix}/{Version}");

        ipc.MapGet("/info", (HostOptions options) => CreateInfo(options));

        ipc.MapPost("/copy", async Task<Results<Ok<ClipEntry>, JsonHttpResult<ErrorResponse>>> (
            ClipService service, CopyRequest request, CancellationToken cancellationToken) =>
        {
            try
            {
                return TypedResults.Ok(await service.CopyAsync(request, cancellationToken));
            }
            catch (InvalidCopyRequestException ex)
            {
                return Error(ex.Message, StatusCodes.Status400BadRequest);
            }
            catch (ClipboardException ex)
            {
                return Error(ex.Message, StatusCodes.Status500InternalServerError);
            }
        });

        ipc.MapGet("/history", (ClipService service, string? query, int? limit, string? session, string? agent, bool? pinned) =>
        {
            var entries = service.Store.List(new HistoryQuery
            {
                Search = query,
                Limit = Math.Clamp(limit ?? 20, 1, 100),
                Session = session,
                Agent = agent,
                PinnedOnly = pinned ?? false,
            });
            return new EntriesResponse(entries, null);
        });

        ipc.MapPost("/restore/{id:long}", async Task<Results<Ok<ClipEntry>, JsonHttpResult<ErrorResponse>>> (
            ClipService service, long id, CancellationToken cancellationToken) =>
        {
            try
            {
                var entry = await service.RestoreAsync(id, cancellationToken);
                return entry is null
                    ? Error($"History entry {id} does not exist.", StatusCodes.Status404NotFound)
                    : TypedResults.Ok(entry);
            }
            catch (ClipboardException ex)
            {
                return Error(ex.Message, StatusCodes.Status500InternalServerError);
            }
        });

        ipc.MapPost("/shutdown", (IHostApplicationLifetime lifetime) =>
        {
            lifetime.StopApplication();
            return TypedResults.Accepted((string?)null);
        });
    }

    public static InfoResponse CreateInfo(HostOptions options) =>
        new(AppInfo.Name, AppInfo.Version, AppPaths.DataDirectory, options.UiUrl.AbsoluteUri, Environment.ProcessId);

    private static JsonHttpResult<ErrorResponse> Error(string message, int statusCode) =>
        TypedResults.Json(new ErrorResponse(message), AppJsonContext.Default.ErrorResponse, statusCode: statusCode);
}
