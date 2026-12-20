using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ClipMcp.Tray.Windows;

/// <summary>
/// Notification area icon for Windows (Shell_NotifyIcon). Win32 delivers clicks as window
/// messages, so the tray owns a hidden window and runs a message loop on its own thread.
/// Left click opens the history, right click shows the menu (built fresh on every click).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed unsafe partial class WindowsTray : ITrayIcon, Notifications.IDesktopNotifier
{
    private const uint WmTrayCallback = WmApp + 1; // our icon's mouse events
    private const uint WmShutdown = WmApp + 2;      // posted by Dispose to end the loop
    private const uint WmUpdateTooltip = WmApp + 3; // posted by SetTooltip
    private const uint WmShowNotification = WmApp + 4; // posted by Show
    private const uint WmApp = 0x8000;
    private const uint WmNull = 0x0000;
    private const uint WmDestroy = 0x0002;
    private const uint WmContextMenu = 0x007B;
    private const uint WmLButtonUp = 0x0202;
    private const uint WmRButtonUp = 0x0205;
    private const uint NinBalloonUserClick = 0x0405; // WM_USER + 5: the notification was clicked

    private const uint NimAdd = 0, NimModify = 1, NimDelete = 2;
    private const uint NifMessage = 0x1, NifIcon = 0x2, NifTip = 0x4, NifInfo = 0x10;
    private const uint NiifUser = 0x4; // the notification shows our icon

    private const uint MfString = 0x0, MfGrayed = 0x1, MfChecked = 0x8, MfSeparator = 0x800;
    private const uint TpmRightButton = 0x2, TpmNoNotify = 0x80, TpmReturnCmd = 0x100;
    private const int SmCxSmIcon = 49;

    // Win32 calls the window procedure without an object; one tray per process is all we need.
    private static WindowsTray? s_instance;

    private readonly TaskCompletionSource<bool> _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Thread? _thread;
    private nint _window;
    private nint _icon;
    private uint _taskbarCreatedMessage;
    private string _tooltip = AppInfo.Name;
    private volatile string _description = string.Empty;
    private Action _onActivate = () => { };
    private IReadOnlyList<TrayMenuItem> _items = [];
    private Notifications.DesktopNotification? _notification; // waiting to be shown
    private Notifications.DesktopNotification? _shownNotification;

    /// <summary>Called with the notification the user clicked; without it a click opens like a left click.</summary>
    public Action<Notifications.DesktopNotification>? NotificationClicked { get; set; }

    public Task<bool> ShowAsync(string tooltip, Action onActivate, CancellationToken cancellationToken)
    {
        if (Interlocked.CompareExchange(ref s_instance, this, null) is not null)
        {
            throw new InvalidOperationException("Only one tray icon per process is supported.");
        }

        _tooltip = tooltip;
        _onActivate = onActivate;
        _thread = new Thread(RunMessageLoop) { IsBackground = true, Name = "clipmcp tray" };
        _thread.Start();
        return _started.Task;
    }

    public void SetMenu(IReadOnlyList<TrayMenuItem> items) => Volatile.Write(ref _items, items);

    public void SetTooltip(string description)
    {
        _description = description;
        if (_window != 0)
        {
            PostMessageW(_window, WmUpdateTooltip, 0, 0); // the icon belongs to the message loop thread
        }
    }

    /// <summary>
    /// Shows a notification from the tray icon; Windows 10 and 11 show it as a toast. A new one
    /// replaces the previous, so <see cref="Notifications.DesktopNotification.ReplacesPrevious"/> needs nothing extra.
    /// </summary>
    public void Show(Notifications.DesktopNotification notification)
    {
        Volatile.Write(ref _notification, notification);
        if (_window != 0)
        {
            PostMessageW(_window, WmShowNotification, 0, 0);
        }
    }

    public void Dispose()
    {
        if (_window != 0 && _thread is not null)
        {
            PostMessageW(_window, WmShutdown, 0, 0);
            _thread.Join(TimeSpan.FromSeconds(5));
        }

        Interlocked.CompareExchange(ref s_instance, null, this);
    }

    private void RunMessageLoop()
    {
        try
        {
            TryEnablePerMonitorDpiAwareness(); // sharp icon and menu on scaled displays
            _window = CreateHiddenWindow();
            _icon = CreateIcon(GetSystemMetrics(SmCxSmIcon));
            _taskbarCreatedMessage = RegisterWindowMessageW("TaskbarCreated");
            if (!AddIcon())
            {
                throw new InvalidOperationException("Shell_NotifyIcon failed.");
            }
        }
        catch (Exception ex)
        {
            _started.TrySetException(ex);
            return;
        }

        _started.TrySetResult(true);

        Msg message;
        while (GetMessageW(&message, 0, 0, 0) > 0)
        {
            TranslateMessage(&message);
            DispatchMessageW(&message);
        }

        DestroyIcon(_icon);
    }

    private nint HandleMessage(nint window, uint message, nuint wParam, nint lParam)
    {
        switch (message)
        {
            case WmTrayCallback:
                switch ((uint)(lParam & 0xFFFF))
                {
                    case WmLButtonUp:
                        RunAction(_onActivate);
                        break;
                    case WmRButtonUp:
                    case WmContextMenu:
                        ShowMenu(window);
                        break;
                    case NinBalloonUserClick:
                        if (NotificationClicked is { } clicked && _shownNotification is { } shown)
                        {
                            RunAction(() => clicked(shown));
                        }
                        else
                        {
                            RunAction(_onActivate);
                        }

                        break;
                }

                return 0;

            case WmUpdateTooltip:
                NotifyIcon(NimModify, NifTip);
                return 0;

            case WmShowNotification:
                if (Interlocked.Exchange(ref _notification, null) is { } notification)
                {
                    _shownNotification = notification;
                    NotifyIcon(NimModify, NifInfo, notification);
                }

                return 0;

            case WmShutdown:
                NotifyIcon(NimDelete, 0);
                DestroyWindow(window);
                return 0;

            case WmDestroy:
                PostQuitMessage(0);
                return 0;
        }

        // Explorer restarted: the notification area is new and empty.
        if (message == _taskbarCreatedMessage && _taskbarCreatedMessage != 0)
        {
            AddIcon();
            return 0;
        }

        return DefWindowProcW(window, message, wParam, lParam);
    }

    private void ShowMenu(nint window)
    {
        var items = Volatile.Read(ref _items);
        var menu = CreatePopupMenu();
        try
        {
            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (item.IsSeparator)
                {
                    AppendMenuW(menu, MfSeparator, 0, null);
                    continue;
                }

                var flags = MfString | (item.IsEnabled ? 0 : MfGrayed) | (item.IsChecked == true ? MfChecked : 0);
                AppendMenuW(menu, flags, (nuint)(i + 1), TrayLabels.ForWin32Menu(item.Label));
            }

            // Required so the menu closes when the user clicks elsewhere (documented TrackPopupMenu quirk).
            SetForegroundWindow(window);
            Point cursor;
            GetCursorPos(&cursor);
            var command = TrackPopupMenuEx(menu, TpmReturnCmd | TpmNoNotify | TpmRightButton, cursor.X, cursor.Y, window, 0);
            PostMessageW(window, WmNull, 0, 0);

            if (command > 0 && command <= items.Count && items[command - 1].OnClick is { } onClick)
            {
                RunAction(onClick);
            }
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    private bool AddIcon() => NotifyIcon(NimAdd, NifMessage | NifIcon | NifTip) || NotifyIcon(NimModify, NifMessage | NifIcon | NifTip);

    private bool NotifyIcon(uint action, uint flags, Notifications.DesktopNotification? notification = null)
    {
        var data = new NotifyIconData
        {
            cbSize = (uint)sizeof(NotifyIconData),
            hWnd = _window,
            uID = 1,
            uFlags = flags,
            uCallbackMessage = WmTrayCallback,
            hIcon = _icon,
        };

        var text = string.IsNullOrEmpty(_description) ? _tooltip : $"{_tooltip}\n{_description}";
        var tip = text.AsSpan(0, Math.Min(text.Length, 127));
        tip.CopyTo(new Span<char>(data.szTip, 128));
        if (notification is not null)
        {
            // Fixed-size buffers including the terminating zero.
            notification.Summary.AsSpan(0, Math.Min(notification.Summary.Length, 63)).CopyTo(new Span<char>(data.szInfoTitle, 64));
            notification.Body.AsSpan(0, Math.Min(notification.Body.Length, 255)).CopyTo(new Span<char>(data.szInfo, 256));
            data.dwInfoFlags = NiifUser;
        }

        return Shell_NotifyIconW(action, &data) != 0;
    }

    private static nint CreateHiddenWindow()
    {
        var instance = GetModuleHandleW(null);
        fixed (char* className = "clipmcp.tray")
        {
            var windowClass = new WndClassEx
            {
                cbSize = (uint)sizeof(WndClassEx),
                lpfnWndProc = &WindowProcedure,
                hInstance = instance,
                lpszClassName = className,
            };

            if (RegisterClassExW(&windowClass) == 0)
            {
                throw new InvalidOperationException($"RegisterClassEx failed ({Marshal.GetLastPInvokeError()}).");
            }

            // A normal (never shown) top-level window: message-only windows miss the TaskbarCreated broadcast.
            var window = CreateWindowExW(0, className, className, 0, 0, 0, 0, 0, 0, 0, instance, 0);
            return window != 0 ? window : throw new InvalidOperationException($"CreateWindowEx failed ({Marshal.GetLastPInvokeError()}).");
        }
    }

    /// <summary>Creates an HICON with alpha channel from the drawn icon.</summary>
    private static nint CreateIcon(int size)
    {
        size = Math.Clamp(size, 16, 256);
        var bgra = TrayIconArt.ToBgra(TrayIconArt.RenderRgba(size));

        var header = new BitmapInfoHeader
        {
            biSize = (uint)sizeof(BitmapInfoHeader), // 40; 32-bit BI_RGB needs no color table
            biWidth = size,
            biHeight = -size, // negative: top row first, like our pixels
            biPlanes = 1,
            biBitCount = 32,
        };

        void* bits;
        var color = CreateDIBSection(0, &header, 0, &bits, 0, 0);
        var mask = CreateBitmap(size, size, 1, 1, null); // all zero: the alpha channel decides
        try
        {
            if (color == 0 || mask == 0)
            {
                throw new InvalidOperationException("Could not create the icon bitmaps.");
            }

            bgra.CopyTo(new Span<byte>(bits, bgra.Length));
            var info = new IconInfo { fIcon = 1, hbmMask = mask, hbmColor = color };
            var icon = CreateIconIndirect(&info);
            return icon != 0 ? icon : throw new InvalidOperationException("CreateIconIndirect failed.");
        }
        finally
        {
            DeleteObject(color); // the icon keeps its own copies
            DeleteObject(mask);
        }
    }

    private static void TryEnablePerMonitorDpiAwareness()
    {
        try
        {
            SetThreadDpiAwarenessContext(-4); // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2
        }
        catch (EntryPointNotFoundException)
        {
            // Windows before 10 1607: keep the system default.
        }
    }

    private static void RunAction(Action action) => ThreadPool.QueueUserWorkItem(_ =>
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

    [UnmanagedCallersOnly]
    private static nint WindowProcedure(nint window, uint message, nuint wParam, nint lParam)
    {
        try
        {
            return s_instance is { } tray && (tray._window == 0 || tray._window == window)
                ? tray.HandleMessage(window, message, wParam, lParam)
                : DefWindowProcW(window, message, wParam, lParam);
        }
        catch (Exception ex)
        {
            // Exceptions must not unwind into Win32.
            Console.Error.WriteLine($"Tray error: {ex.Message}");
            return 0;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NotifyIconData
    {
        public uint cbSize;
        public nint hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public nint hIcon;
        public fixed char szTip[128];
        public uint dwState;
        public uint dwStateMask;
        public fixed char szInfo[256];
        public uint uVersion;
        public fixed char szInfoTitle[64];
        public uint dwInfoFlags;
        public Guid guidItem;
        public nint hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WndClassEx
    {
        public uint cbSize;
        public uint style;
        public delegate* unmanaged<nint, uint, nuint, nint, nint> lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public nint hInstance;
        public nint hIcon;
        public nint hCursor;
        public nint hbrBackground;
        public char* lpszMenuName;
        public char* lpszClassName;
        public nint hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public nint hwnd;
        public uint message;
        public nuint wParam;
        public nint lParam;
        public uint time;
        public Point pt;
        public uint lPrivate;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IconInfo
    {
        public int fIcon;
        public uint xHotspot;
        public uint yHotspot;
        public nint hbmMask;
        public nint hbmColor;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [LibraryImport("shell32.dll")]
    private static partial int Shell_NotifyIconW(uint message, NotifyIconData* data);

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial ushort RegisterClassExW(WndClassEx* windowClass);

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial nint CreateWindowExW(
        uint exStyle, char* className, char* windowName, uint style, int x, int y, int width, int height,
        nint parent, nint menu, nint instance, nint param);

    [LibraryImport("user32.dll")]
    private static partial nint DefWindowProcW(nint window, uint message, nuint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    private static partial int GetMessageW(Msg* message, nint window, uint filterMin, uint filterMax);

    [LibraryImport("user32.dll")]
    private static partial int TranslateMessage(Msg* message);

    [LibraryImport("user32.dll")]
    private static partial nint DispatchMessageW(Msg* message);

    [LibraryImport("user32.dll")]
    private static partial int PostMessageW(nint window, uint message, nuint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    private static partial void PostQuitMessage(int exitCode);

    [LibraryImport("user32.dll")]
    private static partial int DestroyWindow(nint window);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterWindowMessageW(string name);

    [LibraryImport("user32.dll")]
    private static partial nint CreatePopupMenu();

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int AppendMenuW(nint menu, uint flags, nuint id, string? text);

    [LibraryImport("user32.dll")]
    private static partial int TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint window, nint parameters);

    [LibraryImport("user32.dll")]
    private static partial int DestroyMenu(nint menu);

    [LibraryImport("user32.dll")]
    private static partial int GetCursorPos(Point* point);

    [LibraryImport("user32.dll")]
    private static partial int SetForegroundWindow(nint window);

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);

    [LibraryImport("user32.dll")]
    private static partial nint SetThreadDpiAwarenessContext(nint context);

    [LibraryImport("user32.dll")]
    private static partial nint CreateIconIndirect(IconInfo* info);

    [LibraryImport("user32.dll")]
    private static partial int DestroyIcon(nint icon);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateDIBSection(nint dc, BitmapInfoHeader* info, uint usage, void** bits, nint section, uint offset);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateBitmap(int width, int height, uint planes, uint bitsPerPixel, void* bits);

    [LibraryImport("gdi32.dll")]
    private static partial int DeleteObject(nint handle);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint GetModuleHandleW(string? moduleName);
}
