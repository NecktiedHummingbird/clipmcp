using System.Runtime.Versioning;
using ClipMcp.Tray;
using Tmds.DBus.Protocol;

namespace ClipMcp.Notifications.Linux;

/// <summary>
/// Desktop notifications over the D-Bus session bus (org.freedesktop.Notifications: KDE, GNOME and
/// most other desktops). Independent of the tray: it also works where no tray exists. The connection
/// is opened on the first notification; after an error the next notification connects again.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class FreedesktopNotifier(Action<DesktopNotification> onClick) : IDesktopNotifier, IDisposable
{
    private const string Service = "org.freedesktop.Notifications";
    private const string ObjectPath = "/org/freedesktop/Notifications";
    private const string DefaultAction = "default"; // the spec's name for a click on the notification itself
    private const int IconSize = 64;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private DBusConnection? _connection;
    private byte[]? _icon;
    private uint _lastId; // read by the signal handler
    private DesktopNotification? _last;

    public void Show(DesktopNotification notification) => _ = ShowAsync(notification);

    public void Dispose()
    {
        _connection?.Dispose();
        _connection = null;
    }

    private async Task ShowAsync(DesktopNotification notification)
    {
        await _gate.WaitAsync();
        try
        {
            if (await ConnectAsync() is not { } connection)
            {
                return;
            }

            var replaces = notification.ReplacesPrevious ? Volatile.Read(ref _lastId) : 0;
            var id = await connection.CallMethodAsync(
                CreateNotify(connection, notification, replaces),
                static (message, _) => message.GetBodyReader().ReadUInt32(),
                null);
            Volatile.Write(ref _last, notification);
            Volatile.Write(ref _lastId, id);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Could not show a notification: {ex.Message}");
            _connection?.Dispose(); // connect again next time (e.g. the session bus restarted)
            _connection = null;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<DBusConnection?> ConnectAsync()
    {
        if (_connection is not null)
        {
            return _connection;
        }

        if (DBusAddress.Session is not { } address)
        {
            return null; // no session bus, e.g. over SSH
        }

        var connection = new DBusConnection(address);
        try
        {
            await connection.ConnectAsync();
            await WatchClicksAsync(connection);
        }
        catch
        {
            connection.Dispose();
            throw;
        }

        _connection = connection;
        return connection;
    }

    private MessageBuffer CreateNotify(DBusConnection connection, DesktopNotification notification, uint replaces)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(Service, ObjectPath, Service, "Notify", "susssasa{sv}i");
        writer.WriteString(AppInfo.Name);           // app_name
        writer.WriteUInt32(replaces);               // replaces_id: 0 = a new notification
        writer.WriteString(string.Empty);           // app_icon: we send pixels as image-data instead
        writer.WriteString(notification.Summary);
        writer.WriteString(EscapeMarkup(notification.Body));

        var actions = writer.WriteArrayStart(DBusType.String);
        writer.WriteString(DefaultAction);
        writer.WriteString(notification.ActionLabel);
        writer.WriteArrayEnd(actions);

        var hints = writer.WriteDictionaryStart();
        writer.WriteDictionaryEntryStart();
        writer.WriteString("image-data"); // the app icon: (width, height, rowstride, has alpha, bits, channels, RGBA)
        _icon ??= TrayIconArt.RenderRgba(IconSize);
        writer.WriteSignature("(iiibiiay)");
        writer.WriteStructureStart();
        writer.WriteInt32(IconSize);
        writer.WriteInt32(IconSize);
        writer.WriteInt32(IconSize * 4);
        writer.WriteBool(true);
        writer.WriteInt32(8);
        writer.WriteInt32(4);
        writer.WriteArray(_icon);
        writer.WriteDictionaryEntryStart();
        writer.WriteString("desktop-entry");
        writer.WriteVariantString(AppInfo.Name);
        writer.WriteDictionaryEnd(hints);

        writer.WriteInt32(-1); // expire_timeout: the desktop's default
        return writer.CreateMessage();
    }

    /// <summary>Runs <c>onClick</c> when the user clicks our latest notification.</summary>
    private async Task WatchClicksAsync(DBusConnection connection)
    {
        var rule = new MatchRule
        {
            Type = MessageType.Signal,
            Path = ObjectPath,
            Interface = Service,
            Member = "ActionInvoked",
        };

        await connection.AddMatchAsync(
            rule,
            static (message, _) =>
            {
                var reader = message.GetBodyReader();
                return (Id: reader.ReadUInt32(), Action: reader.ReadString());
            },
            signal =>
            {
                if (signal.HasValue && signal.Value.Action == DefaultAction && signal.Value.Id == Volatile.Read(ref _lastId)
                    && Volatile.Read(ref _last) is { } clicked)
                {
                    ThreadPool.QueueUserWorkItem(_ => RunClick(clicked));
                }
            });
    }

    private void RunClick(DesktopNotification clicked)
    {
        try
        {
            onClick(clicked);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Notification action failed: {ex.Message}");
        }
    }

    /// <summary>Bodies may be read as a small markup subset (KDE, GNOME); show the text as it is.</summary>
    internal static string EscapeMarkup(string text) =>
        text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
}
