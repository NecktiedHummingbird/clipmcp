using ClipMcp.Model;
using ClipMcp.Storage;
using Microsoft.Data.Sqlite;

namespace ClipMcp.Tests.Storage;

public sealed class HistoryStoreTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("clipmcp-test-").FullName;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, recursive: true);
    }

    private HistoryStore CreateStore(int maxEntries = 100, TimeProvider? time = null) =>
        new(Path.Combine(_dir, "history.db"), maxEntries, time);

    private sealed class ManualTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static NewClip Text(string text, string? title = null, string? agent = null, string? session = null) => new()
    {
        Title = title ?? text,
        Kind = ClipKind.Text,
        Text = text,
        Agent = agent,
        Session = session,
    };

    [Fact]
    public void Add_and_get_round_trips_all_fields()
    {
        var store = CreateStore();

        var added = store.Add(new NewClip
        {
            Title = "Snippet",
            Kind = ClipKind.Html,
            Html = "<b>hi</b>",
            Text = "hi",
            Agent = "claude-code",
            Session = "s1",
            WorkingDirectory = "/tmp/project",
        });

        var loaded = store.Get(added.Id);
        Assert.NotNull(loaded);
        Assert.Equal("Snippet", loaded.Title);
        Assert.Equal(ClipKind.Html, loaded.Kind);
        Assert.Equal("<b>hi</b>", loaded.Html);
        Assert.Equal("hi", loaded.Text);
        Assert.Equal("claude-code", loaded.Agent);
        Assert.Equal("s1", loaded.Session);
        Assert.Equal("/tmp/project", loaded.WorkingDirectory);
        Assert.Equal(11, loaded.SizeBytes);
        Assert.False(loaded.Pinned);
    }

    [Fact]
    public void Images_are_stored_separately()
    {
        var store = CreateStore();
        byte[] png = [1, 2, 3, 4];

        var added = store.Add(new NewClip { Title = "img", Kind = ClipKind.Image, Png = png, ImageWidth = 2, ImageHeight = 1 });

        Assert.Equal(png, store.GetImage(added.Id));
        Assert.Equal(2, store.Get(added.Id)!.ImageWidth);
        Assert.Null(store.GetImage(added.Id + 1));
    }

    [Fact]
    public void List_returns_newest_first_and_supports_paging()
    {
        var store = CreateStore();
        var ids = Enumerable.Range(1, 5).Select(i => store.Add(Text($"entry {i}")).Id).ToList();

        var firstPage = store.List(new HistoryQuery { Limit = 2 });
        Assert.Equal([ids[4], ids[3]], firstPage.Select(e => e.Id));

        var secondPage = store.List(new HistoryQuery { Limit = 2, BeforeId = firstPage[^1].Id });
        Assert.Equal([ids[2], ids[1]], secondPage.Select(e => e.Id));
    }

    [Fact]
    public void Search_matches_word_prefixes_in_title_and_content()
    {
        var store = CreateStore();
        store.Add(Text("SELECT * FROM customers", title: "Query"));
        store.Add(Text("dotnet publish -c Release", title: "Build command"));

        Assert.Equal("Query", Assert.Single(store.List(new HistoryQuery { Search = "custom" })).Title);
        Assert.Equal("Build command", Assert.Single(store.List(new HistoryQuery { Search = "build rel" })).Title);
        Assert.Empty(store.List(new HistoryQuery { Search = "nothing" }));
    }

    [Fact]
    public void Search_with_special_characters_does_not_break_the_query()
    {
        var store = CreateStore();
        store.Add(Text("say \"hello\" (world) AND NOT -x"));

        var result = store.List(new HistoryQuery { Search = "\"hello\" (world) NOT -x*" });

        Assert.Single(result);
    }

    [Fact]
    public void List_filters_by_agent_and_session()
    {
        var store = CreateStore();
        store.Add(Text("a", agent: "claude-code", session: "s1"));
        store.Add(Text("b", agent: "claude-code", session: "s2"));
        store.Add(Text("c", agent: "other", session: "s1"));

        Assert.Equal(2, store.List(new HistoryQuery { Agent = "claude-code" }).Count);
        Assert.Equal("a", Assert.Single(store.List(new HistoryQuery { Agent = "claude-code", Session = "s1" })).Title);

        var (agents, sessions) = store.GetFacets();
        Assert.Equal(["other", "claude-code"], agents);
        Assert.Equal(["s1", "s2"], sessions.Select(session => session.Id));
    }

    [Fact]
    public void Pruning_keeps_the_newest_unpinned_entries_and_all_pinned_ones()
    {
        var store = CreateStore(maxEntries: 3);
        var pinned = store.Add(Text("pinned"));
        store.SetPinned(pinned.Id, true);
        var oldest = store.Add(Text("oldest"));

        for (var i = 0; i < 3; i++)
        {
            store.Add(Text($"new {i}"));
        }

        Assert.NotNull(store.Get(pinned.Id));
        Assert.Null(store.Get(oldest.Id));
        Assert.Equal(4, store.List(new HistoryQuery()).Count);
    }

    [Fact]
    public void Deleting_an_image_entry_removes_its_blob()
    {
        var store = CreateStore();
        var added = store.Add(new NewClip { Title = "img", Kind = ClipKind.Image, Png = [9] });

        Assert.True(store.Delete(added.Id));

        Assert.Null(store.Get(added.Id));
        Assert.Null(store.GetImage(added.Id));
        Assert.False(store.Delete(added.Id));
    }

    [Fact]
    public void DeleteAll_keeping_pinned_removes_only_unpinned_entries()
    {
        var store = CreateStore();
        var pinned = store.Add(Text("keep me"));
        store.SetPinned(pinned.Id, true);
        store.Add(Text("one"));
        store.Add(new NewClip { Title = "img", Kind = ClipKind.Image, Png = [9] });

        Assert.Equal(2, store.DeleteAll(keepPinned: true));

        Assert.Equal([pinned.Id], store.List(new HistoryQuery()).Select(entry => entry.Id));
        Assert.Empty(store.List(new HistoryQuery { Search = "one" }));
    }

    [Fact]
    public void DeleteAll_removes_pinned_entries_too()
    {
        var store = CreateStore();
        var pinned = store.Add(Text("pinned"));
        store.SetPinned(pinned.Id, true);
        store.Add(Text("other"));

        Assert.Equal(2, store.DeleteAll(keepPinned: false));
        Assert.Empty(store.List(new HistoryQuery()));
        Assert.Equal(0, store.DeleteAll(keepPinned: false));
    }

    [Fact]
    public void Pins_and_unpins_several_entries_at_once()
    {
        var store = CreateStore();
        var first = store.Add(Text("first"));
        var second = store.Add(Text("second"));
        var other = store.Add(Text("other"));

        Assert.Equal(2, store.SetPinned([first.Id, second.Id, 9999], pinned: true));
        Assert.Equal([second.Id, first.Id], store.List(new HistoryQuery { PinnedOnly = true }).Select(entry => entry.Id));

        Assert.Equal(1, store.SetPinned([first.Id], pinned: false));
        Assert.Equal([second.Id], store.List(new HistoryQuery { PinnedOnly = true }).Select(entry => entry.Id));
        Assert.False(store.Get(other.Id)!.Pinned);
    }

    [Fact]
    public void Deletes_several_entries_at_once_and_skips_unknown_ids()
    {
        var store = CreateStore();
        var first = store.Add(Text("first"));
        var image = store.Add(new NewClip { Title = "img", Kind = ClipKind.Image, Png = [9] });
        var kept = store.Add(Text("kept"));

        Assert.Equal(2, store.Delete([first.Id, image.Id, image.Id, 9999]));

        Assert.Equal([kept.Id], store.List(new HistoryQuery()).Select(entry => entry.Id));
        Assert.Null(store.GetImage(image.Id));
        Assert.Equal(0, store.Delete([]));
    }

    [Fact]
    public void Deleted_entries_are_no_longer_found_by_search()
    {
        var store = CreateStore();
        var added = store.Add(Text("unique-word"));
        store.Delete(added.Id);

        Assert.Empty(store.List(new HistoryQuery { Search = "unique" }));
    }

    [Fact]
    public void Last_used_is_the_creation_until_the_entry_is_copied_again()
    {
        var time = new ManualTime(new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero));
        var store = CreateStore(time: time);
        var added = store.Add(Text("x"));
        Assert.Equal(added.CreatedAt, added.LastUsedAt);

        time.Now = time.Now.AddMinutes(5);
        Assert.True(store.MarkUsed(added.Id));

        Assert.Equal(time.Now, store.Get(added.Id)!.LastUsedAt);
        Assert.Equal(time.Now, Assert.Single(store.List(new HistoryQuery())).LastUsedAt);
    }

    [Fact]
    public void Change_monitor_sees_writes_from_other_store_instances()
    {
        var store = CreateStore();
        using var monitor = store.CreateChangeMonitor();
        Assert.False(monitor.HasChanged());

        // A second instance simulates another process (separate connections).
        CreateStore().Add(Text("from elsewhere"));

        Assert.True(monitor.HasChanged());
        Assert.False(monitor.HasChanged());
    }

    [Fact]
    public async Task Parallel_writers_do_not_fail()
    {
        var stores = Enumerable.Range(0, 4).Select(_ => CreateStore(maxEntries: 1000)).ToArray();

        await Task.WhenAll(stores.Select((store, s) => Task.Run(() =>
        {
            for (var i = 0; i < 25; i++)
            {
                store.Add(Text($"writer {s} entry {i}"));
            }
        }, TestContext.Current.CancellationToken)));

        Assert.Equal(100, stores[0].List(new HistoryQuery { Limit = 500 }).Count);
    }

    [Theory]
    [InlineData("  ", null)]
    [InlineData("foo", "\"foo\"*")]
    [InlineData("foo bar", "\"foo\"* \"bar\"*")]
    [InlineData("a\"b", "\"a\"\"b\"*")]
    public void BuildFtsQuery_quotes_every_word(string input, string? expected) =>
        Assert.Equal(expected, HistoryStore.BuildFtsQuery(input));

    [Fact]
    public void MakePreview_collapses_whitespace_and_truncates()
    {
        Assert.Equal("a b c", HistoryStore.MakePreview("  a\n\n b\t c  "));
        Assert.Equal(201, HistoryStore.MakePreview(new string('x', 500)).Length);
    }

    [Fact]
    public void Empty_sessions_are_removed_right_away_with_zero_retention()
    {
        var store = CreateStore();
        store.EmptySessionRetention = TimeSpan.Zero;
        var entry = store.Add(Text("a", session: "s1"));

        store.Delete(entry.Id);

        Assert.False(store.RenameSession("s1", "gone")); // no row left to rename
    }

    [Fact]
    public void Empty_sessions_are_kept_forever_without_retention()
    {
        var store = CreateStore();
        var first = store.Add(Text("a", session: "s1"));
        store.RenameSession("s1", "My name");

        store.DeleteAll(keepPinned: false);
        store.SweepEmptySessions();
        var later = store.Add(Text("b", session: "s1"));

        Assert.Equal("My name", later.SessionName);
        Assert.NotEqual(first.Id, later.Id);
    }

    [Fact]
    public void Empty_sessions_are_removed_after_the_retention_unless_used_again()
    {
        var time = new ManualTime(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        var store = CreateStore(time: time);
        store.EmptySessionRetention = TimeSpan.FromDays(7);
        store.Delete(store.Add(Text("a", session: "kept")).Id);
        store.Delete([store.Add(Text("b", session: "expires")).Id]);
        store.RenameSession("kept", "Kept");

        time.Now = time.Now.AddDays(6);
        store.Add(Text("c", session: "kept")); // used again: no longer empty
        store.SweepEmptySessions();
        Assert.True(store.RenameSession("expires", "still there"));

        time.Now = time.Now.AddDays(2); // 8 days after "expires" became empty
        store.SweepEmptySessions();

        Assert.False(store.RenameSession("expires", "gone"));
        Assert.Equal("Kept", Assert.Single(store.GetFacets().Sessions).Name);
    }

    [Fact]
    public void Sessions_get_an_automatic_name_from_folder_and_time()
    {
        var store = CreateStore();

        var entry = store.Add(Text("a", session: "s1") with { WorkingDirectory = "/home/u/repos/clipboard-mcp" });

        Assert.StartsWith("clipboard-mcp · ", entry.SessionName);
        Assert.Matches(@"\d{4}-\d{2}-\d{2} \d{2}:\d{2}$", entry.SessionName);
    }

    [Fact]
    public void The_agents_name_is_kept_and_the_users_name_wins()
    {
        var store = CreateStore();
        store.Add(Text("a", session: "s1") with { SessionName = "Tray  icon\nwork" });
        var later = store.Add(Text("b", session: "s1")); // no name: the agent's name stays

        Assert.Equal("Tray icon work", later.SessionName);

        Assert.True(store.RenameSession("s1", "My name"));
        store.Add(Text("c", session: "s1") with { SessionName = "Agent again" });
        var session = Assert.Single(store.GetFacets().Sessions);
        Assert.Equal(new SessionInfo("s1", "My name", Renamed: true), session);

        Assert.True(store.RenameSession("s1", " ")); // reset: the agent's latest name shows again
        Assert.Equal("Agent again", store.Get(later.Id)!.SessionName);
        Assert.False(store.RenameSession("unknown", "x"));
    }

    [Fact]
    public void Search_also_matches_session_names()
    {
        var store = CreateStore();
        store.Add(Text("alpha", session: "s1") with { SessionName = "Tray icon" });
        store.Add(Text("beta", session: "s2") with { SessionName = "Settings 100%" });

        Assert.Equal("alpha", Assert.Single(store.List(new HistoryQuery { Search = "tray" })).Title);
        Assert.Equal("beta", Assert.Single(store.List(new HistoryQuery { Search = "100%" })).Title);
        Assert.Empty(store.List(new HistoryQuery { Search = "1%" })); // % is literal, not a wildcard
    }

    [Fact]
    public void Migration_from_version_1_names_existing_sessions()
    {
        var path = Path.Combine(_dir, "history.db");
        using (var connection = new SqliteConnection($"Data Source={path}"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = Schema.CreateV1 + """
                INSERT INTO entries (title, kind, text, size_bytes, session, cwd, created_at)
                VALUES ('old', 0, 'old', 3, 's-old', '/work/project', 1766050000000);
                PRAGMA user_version = 1;
                """;
            command.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();
        var store = CreateStore();

        var entry = Assert.Single(store.List(new HistoryQuery()));
        Assert.StartsWith("project · 2025-12-18 ", entry.SessionName);
        Assert.Equal("new", store.Add(Text("new", session: "s-old")).Title); // still writable
    }

    [Fact]
    public void Migration_from_version_2_keeps_sessions_and_tracks_empty_ones()
    {
        var path = Path.Combine(_dir, "history.db");
        using (var connection = new SqliteConnection($"Data Source={path}"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = Schema.CreateV1 + Schema.CreateV2 + """
                INSERT INTO sessions (id, auto_name, user_name) VALUES ('s-old', 'auto', 'Mine');
                PRAGMA user_version = 2;
                """;
            command.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();
        var store = CreateStore();

        Assert.Equal("Mine", store.Add(Text("new", session: "s-old")).SessionName);
        store.EmptySessionRetention = TimeSpan.Zero;
        store.DeleteAll(keepPinned: false);
        Assert.False(store.RenameSession("s-old", "gone"));
    }

    [Fact]
    public void Deleting_all_entries_forgets_their_sessions_with_zero_retention()
    {
        var store = CreateStore();
        store.EmptySessionRetention = TimeSpan.Zero;
        store.Add(Text("a", session: "s1") with { SessionName = "x" });

        store.DeleteAll(keepPinned: false);

        Assert.Empty(store.GetFacets().Sessions);
        Assert.False(store.RenameSession("s1", "y"));
    }
}
