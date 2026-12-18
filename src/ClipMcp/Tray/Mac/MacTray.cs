using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using ClipMcp.Imaging;

namespace ClipMcp.Tray.Mac;

/// <summary>
/// Menu bar icon for macOS (NSStatusItem with an NSMenu) through the Objective-C runtime.
/// All AppKit calls run on the main thread via <see cref="MacMainThread"/>. Clicking the icon
/// opens the menu; menu items call back into <see cref="ItemClicked"/> with their index as tag.
/// </summary>
[SupportedOSPlatform("macos")]
public sealed unsafe class MacTray : ITrayIcon
{
    private const long NSApplicationActivationPolicyAccessory = 1; // no Dock icon, no app menu
    private const double NSVariableStatusItemLength = -1;
    private const long NSControlStateValueOn = 1;

    // AppKit calls the action method without a managed object; one tray per process.
    private static MacTray? s_instance;

    private nint _statusItem;
    private string _tooltip = AppInfo.Name;
    private nint _target;
    private IReadOnlyList<TrayMenuItem> _items = []; // only touched on the main thread

    public Task<bool> ShowAsync(string tooltip, Action onActivate, CancellationToken cancellationToken)
    {
        if (!MacMainThread.IsRunning)
        {
            return Task.FromResult(false); // e.g. in tests: nobody serves the main thread
        }

        if (Interlocked.CompareExchange(ref s_instance, this, null) is not null)
        {
            throw new InvalidOperationException("Only one tray icon per process is supported.");
        }

        var shown = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        MacMainThread.Post(() =>
        {
            try
            {
                CreateStatusItem(tooltip);
                shown.TrySetResult(true);
            }
            catch (Exception ex)
            {
                shown.TrySetException(ex);
            }
        });
        return shown.Task;
    }

    public void SetMenu(IReadOnlyList<TrayMenuItem> items) => MacMainThread.Post(() => ApplyMenu(items));

    public void SetTooltip(string description) => MacMainThread.Post(() =>
    {
        if (_statusItem != 0)
        {
            ObjC.Send(ObjC.Send(_statusItem, "button"), "setToolTip:", ObjC.String($"{_tooltip}\n{description}"));
        }
    });

    public void Dispose()
    {
        MacMainThread.Post(() =>
        {
            if (_statusItem != 0)
            {
                ObjC.Send(ObjC.Send(ObjC.Class("NSStatusBar"), "systemStatusBar"), "removeStatusItem:", _statusItem);
                ObjC.Send(_statusItem, "release");
                _statusItem = 0;
            }
        });
        Interlocked.CompareExchange(ref s_instance, null, this);
    }

    private void CreateStatusItem(string tooltip)
    {
        _tooltip = tooltip;
        ObjC.EnsureAppKitLoaded();
        var application = ObjC.Send(ObjC.Class("NSApplication"), "sharedApplication");
        ObjC.Send(application, "setActivationPolicy:", NSApplicationActivationPolicyAccessory);
        ObjC.Send(application, "finishLaunching");

        var statusBar = ObjC.Send(ObjC.Class("NSStatusBar"), "systemStatusBar");
        _statusItem = ObjC.Send(ObjC.Send(statusBar, "statusItemWithLength:", NSVariableStatusItemLength), "retain");

        // A "template" image: macOS tints it to match the light or dark menu bar.
        const int pixels = 36; // 18 pt at 2x
        var png = PngEncoder.EncodeRgba(pixels, pixels, TrayIconArt.RenderRgba(pixels, template: true));
        var image = ObjC.Send(ObjC.Send(ObjC.Class("NSImage"), "alloc"), "initWithData:", ObjC.Data(png));
        ObjC.Send(image, "setTemplate:", true);
        ObjC.Send(image, "setSize:", new ObjC.Size(18, 18));

        var button = ObjC.Send(_statusItem, "button");
        ObjC.Send(button, "setImage:", image);
        ObjC.Send(button, "setToolTip:", ObjC.String(tooltip));
        ObjC.Send(image, "release");

        var targetClass = ObjC.RegisterActionClass("ClipMcpTrayTarget", "itemClicked:", &ItemClicked);
        _target = ObjC.Send(ObjC.Send(targetClass, "alloc"), "init");

        MacMainThread.StartEventDispatch(application);
    }

    private void ApplyMenu(IReadOnlyList<TrayMenuItem> items)
    {
        if (_statusItem == 0)
        {
            return;
        }

        _items = items;
        var menu = ObjC.Send(ObjC.Send(ObjC.Class("NSMenu"), "alloc"), "init");
        ObjC.Send(menu, "setAutoenablesItems:", false);

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item.IsSeparator)
            {
                ObjC.Send(menu, "addItem:", ObjC.Send(ObjC.Class("NSMenuItem"), "separatorItem"));
                continue;
            }

            var menuItem = ObjC.Send(
                ObjC.Send(ObjC.Class("NSMenuItem"), "alloc"),
                "initWithTitle:action:keyEquivalent:",
                ObjC.String(item.Label),
                ObjC.Selector("itemClicked:"),
                ObjC.String(string.Empty));
            ObjC.Send(menuItem, "setTarget:", _target);
            ObjC.Send(menuItem, "setTag:", (long)i);
            ObjC.Send(menuItem, "setEnabled:", item.IsEnabled);
            if (item.IsChecked == true)
            {
                ObjC.Send(menuItem, "setState:", NSControlStateValueOn);
            }

            ObjC.Send(menu, "addItem:", menuItem);
            ObjC.Send(menuItem, "release"); // the menu keeps it
        }

        ObjC.Send(_statusItem, "setMenu:", menu);
        ObjC.Send(menu, "release"); // the status item keeps it
    }

    /// <summary>Action method of our target object, called by AppKit on the main thread.</summary>
    [UnmanagedCallersOnly]
    private static void ItemClicked(nint self, nint selector, nint sender)
    {
        try
        {
            var index = (int)ObjC.SendLong(sender, "tag");
            if (s_instance?._items is { } items && index >= 0 && index < items.Count && items[index].OnClick is { } onClick)
            {
                // Off the main thread: the action may block, and menus must stay responsive.
                ThreadPool.QueueUserWorkItem(_ => Run(onClick));
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Tray error: {ex.Message}"); // must not unwind into AppKit
        }

        static void Run(Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Tray action failed: {ex.Message}");
            }
        }
    }
}
