using System.Net;
using System.Net.Sockets;
using ClipMcp.Core;
using ClipMcp.Service;
using ClipMcp.Tests.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace ClipMcp.Tests.Service;

/// <summary>Runs a real host (Kestrel on a Unix socket and a TCP port) against a fake clipboard.</summary>
public sealed class HostIntegrationTests : IAsyncLifetime
{
    private readonly string _dir = Directory.CreateTempSubdirectory("clipmcp-host-").FullName;
    private readonly FakeClipboard _clipboard = new();
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;
    private WebApplication _app = null!;
    private HostClient _client = null!;
    private string SocketPath => Path.Combine(_dir, "host.sock");

    public async ValueTask InitializeAsync()
    {
        var options = new HostOptions
        {
            DatabasePath = Path.Combine(_dir, "history.db"),
            SocketPath = SocketPath,
            Port = 0, // any free port
            UseIPv6 = false,
            MaxEntryBytes = 1000,
            ConfigPath = Path.Combine(_dir, "config.json"),
        };

        HostApp.PrepareSocket(SocketPath);
        _app = HostApp.Build(options, _clipboard);
        await _app.StartAsync(_ct);
        _client = new HostClient(SocketPath);
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _app.StopAsync(CancellationToken.None);
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public async Task Info_is_available_over_the_socket()
    {
        var info = await _client.GetInfoAsync(_ct);

        Assert.Equal("clipmcp", info.Name);
        Assert.Equal(Environment.ProcessId, info.ProcessId);
    }

    [Fact]
    public async Task Copy_sets_clipboard_and_records_history()
    {
        var entry = await _client.CopyAsync(new CopyRequest { Text = "hello", Agent = "agent-x", Session = "s1" }, _ct);

        Assert.Equal("hello", Assert.Single(_clipboard.Calls).Text);
        var listed = Assert.Single(await _client.ListAsync(null, 10, session: "s1", agent: null, pinnedOnly: false, _ct));
        Assert.Equal(entry.Id, listed.Id);
        Assert.Equal("agent-x", listed.Agent);
    }

    [Fact]
    public async Task Restore_puts_an_entry_back()
    {
        var entry = await _client.CopyAsync(new CopyRequest { Html = "<i>x</i>", Text = "x" }, _ct);
        _clipboard.Calls.Clear();

        await _client.RestoreAsync(entry.Id, _ct);

        Assert.Equal("<i>x</i>", Assert.Single(_clipboard.Calls).Html);
    }

    [Fact]
    public async Task Errors_carry_a_readable_message()
    {
        var invalid = await Assert.ThrowsAsync<HostRequestException>(() => _client.CopyAsync(new CopyRequest(), _ct));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Contains("Nothing to copy", invalid.Message);

        var missing = await Assert.ThrowsAsync<HostRequestException>(() => _client.RestoreAsync(4711, _ct));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Contains("4711", missing.Message);

        _clipboard.Fail = true;
        var failed = await Assert.ThrowsAsync<HostRequestException>(() => _client.CopyAsync(new CopyRequest { Text = "x" }, _ct));
        Assert.Contains("fake failure", failed.Message);
    }

    [Fact]
    public async Task Ui_deletes_selected_entries_only_from_its_own_origin()
    {
        var first = await _client.CopyAsync(new CopyRequest { Text = "one" }, _ct);
        var second = await _client.CopyAsync(new CopyRequest { Text = "two" }, _ct);
        var kept = await _client.CopyAsync(new CopyRequest { Text = "three" }, _ct);
        var tcpAddress = _app.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.First(a => a.StartsWith("http://127.0.0.1"));
        using var tcp = new HttpClient { BaseAddress = new Uri(tcpAddress) };
        var body = $$"""{"ids":[{{first.Id}},{{second.Id}}]}""";

        HttpRequestMessage Delete(string origin) => new(HttpMethod.Post, "/api/entries/delete")
        {
            Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
            Headers = { { "Origin", origin } },
        };

        Assert.Equal(HttpStatusCode.Forbidden, (await tcp.SendAsync(Delete("http://evil.example"), _ct)).StatusCode);
        var response = await tcp.SendAsync(Delete(tcpAddress.TrimEnd('/')), _ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"deleted\":2", await response.Content.ReadAsStringAsync(_ct));
        var listed = Assert.Single(await _client.ListAsync(null, 10, session: null, agent: null, pinnedOnly: false, _ct));
        Assert.Equal(kept.Id, listed.Id);
    }

    [Fact]
    public async Task Ipc_is_not_reachable_over_tcp_and_ui_not_over_the_socket()
    {
        var tcpAddress = _app.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.First(a => a.StartsWith("http://127.0.0.1"));
        using var tcp = new HttpClient { BaseAddress = new Uri(tcpAddress) };
        using var socket = CreateSocketHttpClient();

        Assert.Equal(HttpStatusCode.Forbidden, (await tcp.GetAsync("/ipc/v1/info", _ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await tcp.GetAsync("/api/info", _ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await socket.GetAsync("/api/info", _ct)).StatusCode);
    }

    [Fact]
    public async Task Missing_host_is_reported_as_not_running()
    {
        using var client = new HostClient(Path.Combine(_dir, "nothing-here.sock"));

        Assert.Null(await client.TryGetInfoAsync(_ct));
        await Assert.ThrowsAsync<HostNotRunningException>(() => client.CopyAsync(new CopyRequest { Text = "x" }, _ct));
    }

    [Fact]
    public async Task Shutdown_stops_the_host()
    {
        await _client.ShutdownAsync(_ct);

        await Task.Delay(TimeSpan.FromSeconds(5), _app.Lifetime.ApplicationStopping).ContinueWith(_ => { }, TaskScheduler.Default);
        Assert.True(_app.Lifetime.ApplicationStopping.IsCancellationRequested);
    }

    [Fact]
    public void Lock_allows_only_one_holder()
    {
        var path = Path.Combine(_dir, "host.lock");
        using var first = HostLock.TryAcquire(path);

        Assert.NotNull(first);
        Assert.Null(HostLock.TryAcquire(path));
    }

    private HttpClient CreateSocketHttpClient() => new(new SocketsHttpHandler
    {
        ConnectCallback = async (_, ct) =>
        {
            var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(SocketPath), ct);
            return new NetworkStream(socket, ownsSocket: true);
        },
    })
    { BaseAddress = new Uri("http://clipmcp/") };
}
