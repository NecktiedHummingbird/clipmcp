using System.Collections.Concurrent;
using System.Runtime.Versioning;

namespace ClipMcp.Tray.Mac;

/// <summary>
/// AppKit (and with it the menu bar icon) only works on the process's main thread. On macOS,
/// <c>Program</c> therefore runs the command on other threads and keeps the main thread here,
/// executing posted work. Once the tray exists, it also dispatches AppKit events (clicks, menus).
/// Without a tray (e.g. <c>clipmcp serve</c>) the thread just sleeps until the command ends.
/// </summary>
[SupportedOSPlatform("macos")]
internal static class MacMainThread
{
    private const ulong NSEventMaskAny = ulong.MaxValue;

    private static readonly ConcurrentQueue<Action> Queue = new();
    private static readonly AutoResetEvent Wake = new(false);
    private static volatile bool s_running;
    private static nint s_application;

    /// <summary>True if the main thread waits for work, i.e. AppKit can be used.</summary>
    public static bool IsRunning => s_running;

    public static void Post(Action action)
    {
        Queue.Enqueue(action);
        Wake.Set();
    }

    /// <summary>Called on the main thread once NSApplication exists: from now on, dispatch its events.</summary>
    public static void StartEventDispatch(nint application) => s_application = application;

    /// <summary>Starts the command and serves the main thread until it has finished.</summary>
    public static Task<int> Run(Func<Task<int>> command)
    {
        s_running = true;
        var task = command();
        var taskDone = ((IAsyncResult)task).AsyncWaitHandle;

        while (!task.IsCompleted)
        {
            RunQueued();
            if (s_application == 0)
            {
                WaitHandle.WaitAny([taskDone, Wake]);
            }
            else
            {
                DispatchEvents();
            }
        }

        RunQueued(); // e.g. removing the icon when the tray is disposed
        s_running = false;
        return task;
    }

    private static void RunQueued()
    {
        while (Queue.TryDequeue(out var action))
        {
            var pool = ObjC.PushAutoreleasePool();
            try
            {
                action();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Main thread task failed: {ex.Message}");
            }
            finally
            {
                ObjC.PopAutoreleasePool(pool);
            }
        }
    }

    /// <summary>Handles AppKit events for up to 100 ms, so posted work never waits long.</summary>
    private static void DispatchEvents()
    {
        var pool = ObjC.PushAutoreleasePool();
        try
        {
            var until = ObjC.Send(ObjC.Class("NSDate"), "dateWithTimeIntervalSinceNow:", 0.1);
            var mode = ObjC.String("kCFRunLoopDefaultMode"); // NSDefaultRunLoopMode
            var nsEvent = ObjC.NextEvent(s_application, NSEventMaskAny, until, mode);
            if (nsEvent != 0)
            {
                ObjC.Send(s_application, "sendEvent:", nsEvent); // opens the menu, runs its actions
            }
        }
        finally
        {
            ObjC.PopAutoreleasePool(pool);
        }
    }
}
