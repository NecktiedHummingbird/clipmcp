using ClipMcp.Model;
using ClipMcp.Notifications;
using ClipMcp.Notifications.Linux;

namespace ClipMcp.Tests.Notifications;

public sealed class CopyNotificationsTests
{
    private readonly List<DesktopNotification> _shown = [];
    private readonly ManualTime _time = new(new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero));
    private bool _enabled = true;

    private CopyNotifications Create() =>
        new(new RecordingNotifier(_shown), () => _enabled, () => NotificationTexts.English, _time);

    private static ClipEntry Entry(string title, string? agent = "claude-code", long id = 1) => new()
    {
        Id = id,
        Title = title,
        Kind = ClipKind.Text,
        SizeBytes = 1,
        Agent = agent,
        CreatedAt = DateTimeOffset.UnixEpoch,
        LastUsedAt = DateTimeOffset.UnixEpoch,
        Pinned = false,
    };

    [Fact]
    public void One_copy_names_the_agent_and_the_title()
    {
        Create().OnCopied(Entry("git status"));

        Assert.Equal(new DesktopNotification("claude-code copied", "git status", "Open history", EntryId: 1), Assert.Single(_shown));
    }

    [Fact]
    public void Without_an_agent_the_summary_is_generic()
    {
        Create().OnCopied(Entry("x", agent: null));

        Assert.Equal("Copied to the clipboard", Assert.Single(_shown).Summary);
    }

    [Fact]
    public void Copies_in_quick_succession_update_one_notification()
    {
        var notifications = Create();
        var id = 0;
        foreach (var title in new[] { "a", "b", "c", "d" })
        {
            notifications.OnCopied(Entry(title, id: ++id));
            _time.Now = _time.Now.AddSeconds(3);
        }

        var last = _shown[^1];
        Assert.Equal("4 entries copied", last.Summary);
        Assert.Equal("• d\n• c\n• b\n…", last.Body); // newest first
        Assert.True(last.ReplacesPrevious);
        Assert.Equal(4, last.EntryId); // a click selects the newest entry
        Assert.False(_shown[0].ReplacesPrevious);
    }

    [Fact]
    public void A_copy_after_a_pause_starts_a_new_notification()
    {
        var notifications = Create();
        notifications.OnCopied(Entry("a"));
        _time.Now += CopyNotifications.GroupWindow + TimeSpan.FromSeconds(1);

        notifications.OnCopied(Entry("b"));

        Assert.Equal(new DesktopNotification("claude-code copied", "b", "Open history", EntryId: 1), _shown[^1]);
    }

    [Fact]
    public void Nothing_is_shown_when_disabled()
    {
        _enabled = false;

        Create().OnCopied(Entry("a"));

        Assert.Empty(_shown);
    }

    [Fact]
    public void Long_titles_are_shortened_to_one_line()
    {
        Create().OnCopied(Entry("first line\nsecond " + new string('x', 200)));

        var body = Assert.Single(_shown).Body;
        Assert.Equal(80, body.Length);
        Assert.StartsWith("first line second x", body);
        Assert.EndsWith("…", body);
    }

    [Fact]
    public void Linux_bodies_escape_markup() =>
        Assert.Equal("a &lt;b&gt; &amp; c", FreedesktopNotifier.EscapeMarkup("a <b> & c"));

    private sealed class RecordingNotifier(List<DesktopNotification> shown) : IDesktopNotifier
    {
        public void Show(DesktopNotification notification) => shown.Add(notification);
    }

    private sealed class ManualTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
