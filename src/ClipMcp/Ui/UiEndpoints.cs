using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using ClipMcp.Clipboard;
using ClipMcp.Core;
using ClipMcp.Model;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;

namespace ClipMcp.Ui;

/// <summary>HTTP API of the history UI, plus the page itself.</summary>
public static class UiEndpoints
{
    private const int DefaultPageSize = 50;

    public static void Map(IEndpointRouteBuilder app)
    {
        var indexHtml = LoadIndexHtml();
        app.MapGet("/", () => Results.Bytes(indexHtml, "text/html; charset=utf-8"));

        var api = app.MapGroup("/api");

        api.MapGet("/info", (Service.HostOptions options) => Service.IpcEndpoints.CreateInfo(options));

        api.MapGet("/entries", (ClipService service, string? q, string? agent, string? session, string? kind,
            bool? pinned, DateTimeOffset? from, DateTimeOffset? to, long? before, int? limit) =>
        {
            var pageSize = Math.Clamp(limit ?? DefaultPageSize, 1, 200);
            var entries = service.Store.List(new HistoryQuery
            {
                Search = q,
                Agent = agent,
                Session = session,
                Kind = Enum.TryParse<ClipKind>(kind, ignoreCase: true, out var parsed) ? parsed : null,
                PinnedOnly = pinned ?? false,
                From = from,
                To = to,
                BeforeId = before,
                Limit = pageSize,
            });

            return new EntriesResponse(entries, entries.Count == pageSize ? entries[^1].Id : null);
        });

        api.MapGet("/facets", (ClipService service) =>
        {
            var (agents, sessions) = service.Store.GetFacets();
            return new FacetsResponse(agents, sessions);
        });

        // The session id goes in the body: overridden ids may contain any character.
        api.MapPost("/sessions/rename", Results<NoContent, NotFound> (ClipService service, RenameSessionRequest request) =>
            service.Store.RenameSession(request.Session, request.Name) ? TypedResults.NoContent() : TypedResults.NotFound());

        api.MapGet("/entries/{id:long}", Results<Ok<ClipEntry>, NotFound> (ClipService service, long id) =>
            service.Store.Get(id) is { } entry ? TypedResults.Ok(entry) : TypedResults.NotFound());

        api.MapGet("/entries/{id:long}/image", IResult (ClipService service, long id) =>
            service.Store.GetImage(id) is { } png ? Results.File(png, "image/png") : Results.NotFound());

        // Puts the history entry on the system clipboard again.
        api.MapPost("/entries/{id:long}/copy", async Task<Results<Ok<ClipEntry>, NotFound, JsonHttpResult<ErrorResponse>>> (
            ClipService service, long id, CancellationToken cancellationToken) =>
        {
            try
            {
                var entry = await service.RestoreAsync(id, cancellationToken);
                return entry is null ? TypedResults.NotFound() : TypedResults.Ok(entry);
            }
            catch (ClipboardException ex)
            {
                return TypedResults.Json(new ErrorResponse(ex.Message), AppJsonContext.Default.ErrorResponse, statusCode: StatusCodes.Status500InternalServerError);
            }
        });

        api.MapPost("/entries/{id:long}/pin", Results<NoContent, NotFound> (ClipService service, long id, PinRequest request) =>
            service.Store.SetPinned(id, request.Pinned) ? TypedResults.NoContent() : TypedResults.NotFound());

        api.MapDelete("/entries/{id:long}", Results<NoContent, NotFound> (ClipService service, long id) =>
            service.Store.Delete(id) ? TypedResults.NoContent() : TypedResults.NotFound());

        api.MapPost("/entries/pin", (ClipService service, PinEntriesRequest request) =>
            new ChangedResponse(service.Store.SetPinned(request.Ids, request.Pinned)));

        // The entries selected in the list. POST, because a DELETE body is not reliably supported.
        api.MapPost("/entries/delete", (ClipService service, DeleteEntriesRequest request) =>
            new DeleteAllResponse(service.Store.Delete(request.Ids)));

        // Bulk delete: everything, or with unpinnedOnly=true everything except pinned entries.
        // Ignores the UI filters on purpose: "all" means the whole history.
        api.MapDelete("/entries", (ClipService service, bool? unpinnedOnly) =>
            new DeleteAllResponse(service.Store.DeleteAll(keepPinned: unpinnedOnly ?? false)));

        api.MapGet("/settings", (Service.SettingsService settings) => settings.Get());

        api.MapPut("/settings", Results<Ok<SettingsResponse>, JsonHttpResult<ErrorResponse>> (
            Service.SettingsService settings, SettingsRequest request) =>
        {
            try
            {
                return TypedResults.Ok(settings.Update(request));
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
            {
                return TypedResults.Json(new ErrorResponse(ex.Message), AppJsonContext.Default.ErrorResponse, statusCode: StatusCodes.Status400BadRequest);
            }
        });

        // Server-sent events: one "changed" event whenever the history changes in any process.
        api.MapGet("/events", (ChangeNotifier notifier, HttpContext context, IHostApplicationLifetime lifetime) =>
        {
            // End the stream on shutdown too; otherwise Kestrel waits for open streams.
            var cancellation = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, lifetime.ApplicationStopping);
            context.Response.RegisterForDispose(cancellation);
            return TypedResults.ServerSentEvents(Changes(notifier, cancellation.Token));
        });
    }

    private static async IAsyncEnumerable<SseItem<string>> Changes(ChangeNotifier notifier, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // Sent right away: the response (and so the browser's "open" event) only goes out with the
        // first event. The UI uses "open" for the live indicator and to read the host version.
        // The retry field tells the browser to reconnect after 1 s instead of its default (Firefox 5 s);
        // the host is local, so trying more often costs nothing.
        yield return new SseItem<string>("1", "ready") { ReconnectionInterval = TimeSpan.FromSeconds(1) };

        while (true)
        {
            try
            {
                await notifier.WaitForChangeAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                yield break;
            }

            yield return new SseItem<string>("1", "changed");
        }
    }

    private static byte[] LoadIndexHtml()
    {
        using var stream = typeof(UiEndpoints).Assembly.GetManifestResourceStream("index.html")
            ?? throw new InvalidOperationException("Embedded resource index.html is missing.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
