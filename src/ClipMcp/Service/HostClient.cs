using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using ClipMcp.Core;
using ClipMcp.Model;
using ClipMcp.Ui;

namespace ClipMcp.Service;

/// <summary>The host is not running (nobody listens on its socket).</summary>
public sealed class HostNotRunningException(string socketPath, Exception? inner = null)
    : Exception($"The clipmcp host is not running (no answer on {socketPath}).", inner);

/// <summary>The host answered with an error; the message is meant for the user or agent.</summary>
public sealed class HostRequestException(string message, HttpStatusCode statusCode) : Exception(message)
{
    public HttpStatusCode StatusCode { get; } = statusCode;
}

/// <summary>Talks to the host over its Unix domain socket (HTTP on top of the socket).</summary>
public sealed class HostClient : IDisposable
{
    private readonly string _socketPath;
    private readonly HttpClient _http;

    public HostClient(string socketPath, TimeSpan? timeout = null)
    {
        _socketPath = socketPath;
        var handler = new SocketsHttpHandler
        {
            ConnectCallback = async (_, cancellationToken) =>
            {
                var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                try
                {
                    await socket.ConnectAsync(new UnixDomainSocketEndPoint(socketPath), cancellationToken);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            },
        };

        // The host name is irrelevant for a socket connection.
        _http = new HttpClient(handler) { BaseAddress = new Uri($"http://clipmcp{IpcEndpoints.Prefix}/{IpcEndpoints.Version}/"), Timeout = timeout ?? TimeSpan.FromSeconds(30) };
    }

    /// <summary>Info about the running host, or null if it does not run.</summary>
    public async Task<InfoResponse?> TryGetInfoAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await GetInfoAsync(cancellationToken);
        }
        catch (HostNotRunningException)
        {
            return null;
        }
    }

    public Task<InfoResponse> GetInfoAsync(CancellationToken cancellationToken = default) =>
        SendAsync(() => _http.GetAsync("info", cancellationToken), AppJsonContext.Default.InfoResponse, cancellationToken);

    public Task<ClipEntry> CopyAsync(CopyRequest request, CancellationToken cancellationToken = default) =>
        SendAsync(() => _http.PostAsJsonAsync("copy", request, AppJsonContext.Default.CopyRequest, cancellationToken),
            AppJsonContext.Default.ClipEntry, cancellationToken);

    public Task<ClipEntry> RestoreAsync(long id, CancellationToken cancellationToken = default) =>
        SendAsync(() => _http.PostAsync($"restore/{id}", null, cancellationToken), AppJsonContext.Default.ClipEntry, cancellationToken);

    public async Task<IReadOnlyList<ClipSummary>> ListAsync(
        string? query, int limit, string? session, string? agent, bool pinnedOnly, CancellationToken cancellationToken = default)
    {
        var parameters = new List<string> { $"limit={limit}" };
        void Add(string name, string? value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                parameters.Add($"{name}={Uri.EscapeDataString(value)}");
            }
        }

        Add("query", query);
        Add("session", session);
        Add("agent", agent);
        if (pinnedOnly)
        {
            parameters.Add("pinned=true");
        }

        var response = await SendAsync(() => _http.GetAsync("history?" + string.Join('&', parameters), cancellationToken),
            AppJsonContext.Default.EntriesResponse, cancellationToken);
        return response.Entries;
    }

    public async Task ShutdownAsync(CancellationToken cancellationToken = default)
    {
        using var response = await SendRawAsync(() => _http.PostAsync("shutdown", null, cancellationToken));
        await EnsureSuccessAsync(response, cancellationToken);
    }

    public void Dispose() => _http.Dispose();

    private async Task<T> SendAsync<T>(Func<Task<HttpResponseMessage>> send, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type,
        CancellationToken cancellationToken)
    {
        using var response = await SendRawAsync(send);
        await EnsureSuccessAsync(response, cancellationToken);
        return await response.Content.ReadFromJsonAsync(type, cancellationToken)
            ?? throw new HostRequestException("The host sent an empty answer.", response.StatusCode);
    }

    private async Task<HttpResponseMessage> SendRawAsync(Func<Task<HttpResponseMessage>> send)
    {
        try
        {
            return await send();
        }
        catch (HttpRequestException ex) when (ex.InnerException is SocketException or IOException || ex.HttpRequestError == HttpRequestError.ConnectionError)
        {
            throw new HostNotRunningException(_socketPath, ex);
        }
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        ErrorResponse? error = null;
        try
        {
            error = await response.Content.ReadFromJsonAsync(AppJsonContext.Default.ErrorResponse, cancellationToken);
        }
        catch (System.Text.Json.JsonException)
        {
            // not an error body from us
        }

        var message = error?.Error ?? $"The host answered {(int)response.StatusCode} {response.ReasonPhrase}.";
        if (response.StatusCode == HttpStatusCode.NotFound && error is null)
        {
            message = "The running clipmcp host does not understand this request; it is probably an older version. Restart it.";
        }

        throw new HostRequestException(message, response.StatusCode);
    }
}
