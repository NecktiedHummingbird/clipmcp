using System.Runtime.Versioning;
using Tmds.DBus.Protocol;

namespace ClipMcp.Tray.Linux;

/// <summary>Small helpers around Tmds.DBus.Protocol for the tray objects.</summary>
[SupportedOSPlatform("linux")]
internal static class DBusReply
{
    /// <summary>Writes the body of a message.</summary>
    public delegate void BodyWriter(ref MessageWriter writer);

    /// <summary>Sends a method reply with the given signature and body.</summary>
    public static void Send(MethodContext context, string signature, BodyWriter writeBody)
    {
        var writer = context.CreateReplyWriter(signature);
        try
        {
            writeBody(ref writer);
            context.Reply(writer.CreateMessage());
        }
        finally
        {
            writer.Dispose();
        }
    }

    public static void SendEmpty(MethodContext context)
    {
        using var writer = context.CreateReplyWriter(null);
        context.Reply(writer.CreateMessage());
    }

    /// <summary>
    /// Runs a menu or click action off the D-Bus dispatch thread (actions may block on the
    /// clipboard or the file system) and logs failures instead of losing them.
    /// </summary>
    public static void RunAction(Action action) => ThreadPool.QueueUserWorkItem(_ =>
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Tray action failed: {ex.Message}");
        }
    });
}
