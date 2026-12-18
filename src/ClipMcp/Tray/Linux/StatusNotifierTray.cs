using System.Runtime.Versioning;
using Tmds.DBus.Protocol;

namespace ClipMcp.Tray.Linux;

/// <summary>
/// Tray icon for Linux desktops via the StatusNotifierItem protocol over the D-Bus session bus
/// (KDE Plasma natively; GNOME with the AppIndicator extension; most other panels).
/// We export two objects: the item (icon, tooltip, click) and its menu (<see cref="DBusMenu"/>),
/// then register the item with the desktop's StatusNotifierWatcher.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class StatusNotifierTray : ITrayIcon
{
    private const string WatcherName = "org.kde.StatusNotifierWatcher";

    private DBusConnection? _connection;
    private DBusMenu? _menu;
    private StatusNotifierItem? _item;
    private string? _busName;

    public async Task<bool> ShowAsync(string tooltip, Action onActivate, CancellationToken cancellationToken)
    {
        if (DBusAddress.Session is not { } address)
        {
            return false; // no session bus, e.g. over SSH
        }

        var connection = new DBusConnection(address);
        try
        {
            await connection.ConnectAsync();
            if (!await NameHasOwnerAsync(connection, WatcherName))
            {
                connection.Dispose();
                return false; // no tray in this desktop
            }

            _menu = new DBusMenu(connection);
            _item = new StatusNotifierItem(tooltip, onActivate);
            connection.AddMethodHandlers([_item, _menu]);

            // The well-known name pattern the specification suggests: org.kde.StatusNotifierItem-<pid>-<n>.
            _busName = $"org.kde.StatusNotifierItem-{Environment.ProcessId}-1";
            await connection.RequestNameAsync(_busName, RequestNameOptions.None);
            _connection = connection;

            await RegisterAsync(connection, _busName);
            await WatchForWatcherRestartAsync(connection, _busName);
            return true;
        }
        catch
        {
            connection.Dispose();
            _connection = null;
            throw;
        }
    }

    public void SetMenu(IReadOnlyList<TrayMenuItem> items) => _menu?.SetItems(items);

    public void SetTooltip(string description)
    {
        if (_item is null || _connection is null || _item.Description == description)
        {
            return;
        }

        _item.Description = description;

        // Tells the panel to read the ToolTip property again.
        using var writer = _connection.GetMessageWriter();
        writer.WriteSignalHeader(null, StatusNotifierItem.ObjectPath, StatusNotifierItem.Interface, "NewToolTip", null);
        _connection.TrySendMessage(writer.CreateMessage());
    }

    public void Dispose()
    {
        // Closing the connection releases our name; the watcher then removes the icon.
        _connection?.Dispose();
        _connection = null;
    }

    private static Task RegisterAsync(DBusConnection connection, string busName)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(WatcherName, "/StatusNotifierWatcher", WatcherName, "RegisterStatusNotifierItem", "s");
        writer.WriteString(busName);
        return connection.CallMethodAsync(writer.CreateMessage());
    }

    /// <summary>If the panel's watcher restarts, it forgets all items; register again.</summary>
    private static async Task WatchForWatcherRestartAsync(DBusConnection connection, string busName)
    {
        var rule = new MatchRule
        {
            Type = MessageType.Signal,
            Sender = "org.freedesktop.DBus",
            Interface = "org.freedesktop.DBus",
            Member = "NameOwnerChanged",
            Arg0 = WatcherName,
        };

        await connection.AddMatchAsync(
            rule,
            static (message, _) =>
            {
                var reader = message.GetBodyReader();
                reader.ReadString();
                reader.ReadString();
                return reader.ReadString(); // new owner, empty when the watcher went away
            },
            notification =>
            {
                if (notification.HasValue && !string.IsNullOrEmpty(notification.Value))
                {
                    _ = RegisterAsync(connection, busName).ContinueWith(
                        task => Console.Error.WriteLine($"Could not register the tray icon again: {task.Exception?.InnerException?.Message}"),
                        TaskContinuationOptions.OnlyOnFaulted);
                }
            },
            emitOnCapturedContext: false);
    }

    private static Task<bool> NameHasOwnerAsync(DBusConnection connection, string name)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader("org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus", "NameHasOwner", "s");
        writer.WriteString(name);
        return connection.CallMethodAsync(writer.CreateMessage(), static (message, _) => message.GetBodyReader().ReadBool(), null);
    }

    /// <summary>The org.kde.StatusNotifierItem object: icon, tooltip and the left click.</summary>
    private sealed class StatusNotifierItem(string tooltip, Action onActivate) : IPathMethodHandler
    {
        public const string ObjectPath = "/StatusNotifierItem";
        public const string Interface = "org.kde.StatusNotifierItem";

        private volatile string _description = string.Empty;

        /// <summary>Second line of the tooltip (localized).</summary>
        public string Description
        {
            get => _description;
            set => _description = value;
        }
        private static readonly int[] IconSizes = [16, 22, 24, 32, 48, 64];

        private static readonly ReadOnlyMemory<byte> IntrospectionXml = """
            <interface name="org.kde.StatusNotifierItem">
              <method name="Activate"><arg type="i" direction="in"/><arg type="i" direction="in"/></method>
              <method name="SecondaryActivate"><arg type="i" direction="in"/><arg type="i" direction="in"/></method>
              <method name="ContextMenu"><arg type="i" direction="in"/><arg type="i" direction="in"/></method>
              <method name="Scroll"><arg type="i" direction="in"/><arg type="s" direction="in"/></method>
              <property name="Category" type="s" access="read"/>
              <property name="Id" type="s" access="read"/>
              <property name="Title" type="s" access="read"/>
              <property name="Status" type="s" access="read"/>
              <property name="IconName" type="s" access="read"/>
              <property name="IconPixmap" type="a(iiay)" access="read"/>
              <property name="ToolTip" type="(sa(iiay)ss)" access="read"/>
              <property name="ItemIsMenu" type="b" access="read"/>
              <property name="Menu" type="o" access="read"/>
              <signal name="NewToolTip"/>
            </interface>
            """u8.ToArray();

        private static readonly string[] PropertyNames =
            ["Category", "Id", "Title", "Status", "IconName", "IconPixmap", "ToolTip", "ItemIsMenu", "Menu"];

        // ARGB32 in network byte order, several sizes so the panel can pick a sharp one.
        private readonly (int Size, byte[] Argb)[] _pixmaps =
            IconSizes.Select(size => (size, TrayIconArt.ToArgbBigEndian(TrayIconArt.RenderRgba(size)))).ToArray();

        public string Path => ObjectPath;

        public bool HandlesChildPaths => false;

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            var request = context.Request;
            if (context.IsDBusIntrospectRequest)
            {
                context.ReplyIntrospectXml([IntrospectionXml], Array.Empty<string>());
            }
            else if (context.IsPropertiesInterfaceRequest)
            {
                HandleProperties(context);
            }
            else if (request.InterfaceAsString == Interface && request.MemberAsString is "Activate" or "SecondaryActivate" or "ContextMenu" or "Scroll")
            {
                if (request.MemberAsString == "Activate")
                {
                    DBusReply.RunAction(onActivate);
                }

                // ContextMenu is not needed: the panel shows our dbusmenu itself.
                DBusReply.SendEmpty(context);
            }
            else
            {
                context.ReplyUnknownMethodError();
            }

            return ValueTask.CompletedTask;
        }

        private void HandleProperties(MethodContext context)
        {
            var reader = context.Request.GetBodyReader();
            if (reader.ReadString() != Interface)
            {
                context.ReplyError("org.freedesktop.DBus.Error.UnknownInterface", "Unknown interface.");
                return;
            }

            switch (context.Request.MemberAsString)
            {
                case "Get":
                    var name = reader.ReadString();
                    if (!PropertyNames.Contains(name))
                    {
                        context.ReplyError("org.freedesktop.DBus.Error.UnknownProperty", $"Unknown property '{name}'.");
                        return;
                    }

                    DBusReply.Send(context, "v", (ref MessageWriter writer) => WriteProperty(ref writer, name));
                    break;
                case "GetAll":
                    DBusReply.Send(context, "a{sv}", (ref MessageWriter writer) =>
                    {
                        var dictionary = writer.WriteDictionaryStart();
                        foreach (var property in PropertyNames)
                        {
                            writer.WriteDictionaryEntryStart();
                            writer.WriteString(property);
                            WriteProperty(ref writer, property);
                        }

                        writer.WriteDictionaryEnd(dictionary);
                    });
                    break;
                default:
                    context.ReplyError("org.freedesktop.DBus.Error.PropertyReadOnly", "Properties are read-only.");
                    break;
            }
        }

        /// <summary>Writes a property value as variant.</summary>
        private void WriteProperty(ref MessageWriter writer, string name)
        {
            switch (name)
            {
                case "Category":
                    writer.WriteVariantString("ApplicationStatus");
                    break;
                case "Id":
                    writer.WriteVariantString(AppInfo.Name);
                    break;
                case "Title":
                    writer.WriteVariantString(tooltip);
                    break;
                case "Status":
                    writer.WriteVariantString("Active");
                    break;
                case "IconName":
                    writer.WriteVariantString(string.Empty); // we provide pixels instead of a theme icon
                    break;
                case "IconPixmap":
                    writer.WriteSignature("a(iiay)");
                    WritePixmaps(ref writer);
                    break;
                case "ToolTip":
                    writer.WriteSignature("(sa(iiay)ss)");
                    writer.WriteStructureStart();
                    writer.WriteString(string.Empty);
                    writer.WriteArrayEnd(writer.WriteArrayStart(DBusType.Struct));
                    writer.WriteString(tooltip);
                    writer.WriteString(Description);
                    break;
                case "ItemIsMenu":
                    writer.WriteVariantBool(false); // left click activates, right click shows the menu
                    break;
                default: // Menu
                    writer.WriteVariantObjectPath(DBusMenu.ObjectPath);
                    break;
            }
        }

        private void WritePixmaps(ref MessageWriter writer)
        {
            var array = writer.WriteArrayStart(DBusType.Struct);
            foreach (var (size, argb) in _pixmaps)
            {
                writer.WriteStructureStart();
                writer.WriteInt32(size);
                writer.WriteInt32(size);
                writer.WriteArray(argb);
            }

            writer.WriteArrayEnd(array);
        }
    }
}
