using System.Runtime.Versioning;
using Tmds.DBus.Protocol;

namespace ClipMcp.Tray.Linux;

/// <summary>
/// The tray menu as a com.canonical.dbusmenu object, which the panel (e.g. Plasma) reads and
/// renders itself. Flat menu: root item 0 with one child per <see cref="TrayMenuItem"/>.
/// Every menu version gets new item ids, so a click on an outdated menu cannot hit the wrong entry.
/// </summary>
[SupportedOSPlatform("linux")]
internal sealed class DBusMenu(DBusConnection connection) : IPathMethodHandler
{
    public const string ObjectPath = "/MenuBar";
    private const string Interface = "com.canonical.dbusmenu";

    private static readonly ReadOnlyMemory<byte> IntrospectionXml = """
        <interface name="com.canonical.dbusmenu">
          <method name="GetLayout"><arg type="i" direction="in"/><arg type="i" direction="in"/><arg type="as" direction="in"/><arg type="u" direction="out"/><arg type="(ia{sv}av)" direction="out"/></method>
          <method name="GetGroupProperties"><arg type="ai" direction="in"/><arg type="as" direction="in"/><arg type="a(ia{sv})" direction="out"/></method>
          <method name="GetProperty"><arg type="i" direction="in"/><arg type="s" direction="in"/><arg type="v" direction="out"/></method>
          <method name="Event"><arg type="i" direction="in"/><arg type="s" direction="in"/><arg type="v" direction="in"/><arg type="u" direction="in"/></method>
          <method name="EventGroup"><arg type="a(isvu)" direction="in"/><arg type="ai" direction="out"/></method>
          <method name="AboutToShow"><arg type="i" direction="in"/><arg type="b" direction="out"/></method>
          <method name="AboutToShowGroup"><arg type="ai" direction="in"/><arg type="ai" direction="out"/><arg type="ai" direction="out"/></method>
          <signal name="LayoutUpdated"><arg type="u"/><arg type="i"/></signal>
          <signal name="ItemsPropertiesUpdated"><arg type="a(ia{sv})"/><arg type="a(ias)"/></signal>
          <property name="Version" type="u" access="read"/>
          <property name="TextDirection" type="s" access="read"/>
          <property name="Status" type="s" access="read"/>
          <property name="IconThemePath" type="as" access="read"/>
        </interface>
        """u8.ToArray();

    private sealed record Snapshot(uint Revision, IReadOnlyList<(int Id, TrayMenuItem Item)> Items);

    private Snapshot _snapshot = new(0, []);
    private int _nextId = 1;

    public string Path => ObjectPath;

    public bool HandlesChildPaths => false;

    public void SetItems(IReadOnlyList<TrayMenuItem> items)
    {
        Snapshot snapshot;
        lock (this)
        {
            var numbered = items.Select(item => (_nextId++, item)).ToList();
            snapshot = _snapshot = new Snapshot(_snapshot.Revision + 1, numbered);
        }

        using var writer = connection.GetMessageWriter();
        writer.WriteSignalHeader(null, ObjectPath, Interface, "LayoutUpdated", "ui");
        writer.WriteUInt32(snapshot.Revision);
        writer.WriteInt32(0);
        connection.TrySendMessage(writer.CreateMessage());
    }

    public ValueTask HandleMethodAsync(MethodContext context)
    {
        var request = context.Request;
        var snapshot = Volatile.Read(ref _snapshot);

        if (context.IsDBusIntrospectRequest)
        {
            context.ReplyIntrospectXml([IntrospectionXml], Array.Empty<string>());
        }
        else if (context.IsPropertiesInterfaceRequest)
        {
            HandleProperties(context);
        }
        else if (request.InterfaceAsString != Interface)
        {
            context.ReplyUnknownMethodError();
        }
        else
        {
            switch (request.MemberAsString)
            {
                case "GetLayout":
                    GetLayout(context, snapshot);
                    break;
                case "GetGroupProperties":
                    GetGroupProperties(context, snapshot);
                    break;
                case "GetProperty":
                    GetProperty(context, snapshot);
                    break;
                case "Event":
                    Event(context, snapshot);
                    break;
                case "EventGroup":
                    EventGroup(context, snapshot);
                    break;
                case "AboutToShow":
                    DBusReply.Send(context, "b", (ref MessageWriter writer) => writer.WriteBool(false)); // always up to date
                    break;
                case "AboutToShowGroup":
                    DBusReply.Send(context, "aiai", (ref MessageWriter writer) =>
                    {
                        writer.WriteArray(Array.Empty<int>());
                        writer.WriteArray(Array.Empty<int>());
                    });
                    break;
                default:
                    context.ReplyUnknownMethodError();
                    break;
            }
        }

        return ValueTask.CompletedTask;
    }

    private static void GetLayout(MethodContext context, Snapshot snapshot)
    {
        var parentId = context.Request.GetBodyReader().ReadInt32();

        DBusReply.Send(context, "u(ia{sv}av)", (ref MessageWriter writer) =>
        {
            writer.WriteUInt32(snapshot.Revision);
            if (parentId != 0)
            {
                WriteItem(ref writer, parentId, Find(snapshot, parentId));
                return;
            }

            writer.WriteStructureStart();
            writer.WriteInt32(0);
            var properties = writer.WriteDictionaryStart();
            writer.WriteDictionaryEntryStart();
            writer.WriteString("children-display");
            writer.WriteVariantString("submenu");
            writer.WriteDictionaryEnd(properties);

            var children = writer.WriteArrayStart(DBusType.Variant);
            foreach (var (id, item) in snapshot.Items)
            {
                writer.WriteSignature("(ia{sv}av)");
                WriteItem(ref writer, id, item);
            }

            writer.WriteArrayEnd(children);
        });
    }

    private static void GetGroupProperties(MethodContext context, Snapshot snapshot)
    {
        var ids = context.Request.GetBodyReader().ReadArrayOfInt32();

        DBusReply.Send(context, "a(ia{sv})", (ref MessageWriter writer) =>
        {
            var array = writer.WriteArrayStart(DBusType.Struct);
            foreach (var (id, item) in snapshot.Items)
            {
                if (ids.Length == 0 || ids.Contains(id))
                {
                    writer.WriteStructureStart();
                    writer.WriteInt32(id);
                    WriteProperties(ref writer, item);
                }
            }

            writer.WriteArrayEnd(array);
        });
    }

    private static void GetProperty(MethodContext context, Snapshot snapshot)
    {
        var reader = context.Request.GetBodyReader();
        var item = Find(snapshot, reader.ReadInt32());
        var name = reader.ReadString();

        switch (name)
        {
            case "label":
                DBusReply.Send(context, "v", (ref MessageWriter writer) =>
                    writer.WriteVariantString(item is null ? string.Empty : TrayLabels.ForDBusMenu(item.Label)));
                break;
            case "enabled":
                DBusReply.Send(context, "v", (ref MessageWriter writer) => writer.WriteVariantBool(item?.IsEnabled ?? false));
                break;
            default:
                context.ReplyError("com.canonical.dbusmenu.Error", $"Unknown property '{name}'.");
                break;
        }
    }

    private static void Event(MethodContext context, Snapshot snapshot)
    {
        var reader = context.Request.GetBodyReader();
        var id = reader.ReadInt32();
        HandleEvent(snapshot, id, reader.ReadString());
        DBusReply.SendEmpty(context);
    }

    private static void EventGroup(MethodContext context, Snapshot snapshot)
    {
        var reader = context.Request.GetBodyReader();
        var end = reader.ReadArrayStart(DBusType.Struct);
        while (reader.HasNext(end))
        {
            reader.AlignStruct();
            var id = reader.ReadInt32();
            var eventId = reader.ReadString();
            reader.ReadVariantValue();
            reader.ReadUInt32();
            HandleEvent(snapshot, id, eventId);
        }

        DBusReply.Send(context, "ai", (ref MessageWriter writer) => writer.WriteArray(Array.Empty<int>()));
    }

    private static TrayMenuItem? Find(Snapshot snapshot, int id) =>
        snapshot.Items.FirstOrDefault(entry => entry.Id == id).Item;

    private static void HandleEvent(Snapshot snapshot, int id, string eventId)
    {
        if (eventId == "clicked" && Find(snapshot, id)?.OnClick is { } onClick)
        {
            DBusReply.RunAction(onClick);
        }
    }

    private static void HandleProperties(MethodContext context)
    {
        var reader = context.Request.GetBodyReader();
        if (reader.ReadString() != Interface)
        {
            context.ReplyError("org.freedesktop.DBus.Error.UnknownInterface", "Unknown interface.");
            return;
        }

        string[] names = ["Version", "TextDirection", "Status", "IconThemePath"];
        switch (context.Request.MemberAsString)
        {
            case "Get":
                var name = reader.ReadString();
                if (!names.Contains(name))
                {
                    context.ReplyError("org.freedesktop.DBus.Error.UnknownProperty", $"Unknown property '{name}'.");
                    return;
                }

                DBusReply.Send(context, "v", (ref MessageWriter writer) => WriteMenuProperty(ref writer, name));
                break;
            case "GetAll":
                DBusReply.Send(context, "a{sv}", (ref MessageWriter writer) =>
                {
                    var dictionary = writer.WriteDictionaryStart();
                    foreach (var property in names)
                    {
                        writer.WriteDictionaryEntryStart();
                        writer.WriteString(property);
                        WriteMenuProperty(ref writer, property);
                    }

                    writer.WriteDictionaryEnd(dictionary);
                });
                break;
            default:
                context.ReplyError("org.freedesktop.DBus.Error.PropertyReadOnly", "Properties are read-only.");
                break;
        }
    }

    private static void WriteMenuProperty(ref MessageWriter writer, string name)
    {
        switch (name)
        {
            case "Version":
                writer.WriteVariantUInt32(3);
                break;
            case "TextDirection":
                writer.WriteVariantString("ltr");
                break;
            case "Status":
                writer.WriteVariantString("normal");
                break;
            default: // IconThemePath
                writer.WriteSignature("as");
                writer.WriteArray(Array.Empty<string>());
                break;
        }
    }

    /// <summary>Writes one layout node (ia{sv}av) without children.</summary>
    private static void WriteItem(ref MessageWriter writer, int id, TrayMenuItem? item)
    {
        writer.WriteStructureStart();
        writer.WriteInt32(id);
        WriteProperties(ref writer, item);
        writer.WriteArrayEnd(writer.WriteArrayStart(DBusType.Variant));
    }

    private static void WriteProperties(ref MessageWriter writer, TrayMenuItem? item)
    {
        var properties = writer.WriteDictionaryStart();
        if (item is null)
        {
            // Unknown id (outdated menu): an empty, harmless node.
        }
        else if (item.IsSeparator)
        {
            Entry(ref writer, "type");
            writer.WriteVariantString("separator");
        }
        else
        {
            Entry(ref writer, "label");
            writer.WriteVariantString(TrayLabels.ForDBusMenu(item.Label));
            if (!item.IsEnabled)
            {
                Entry(ref writer, "enabled");
                writer.WriteVariantBool(false);
            }

            if (item.IsChecked is { } isChecked)
            {
                Entry(ref writer, "toggle-type");
                writer.WriteVariantString("checkmark");
                Entry(ref writer, "toggle-state");
                writer.WriteVariantInt32(isChecked ? 1 : 0);
            }
        }

        writer.WriteDictionaryEnd(properties);

        static void Entry(ref MessageWriter writer, string key)
        {
            writer.WriteDictionaryEntryStart();
            writer.WriteString(key);
        }
    }
}
