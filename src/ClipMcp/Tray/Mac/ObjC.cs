using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ClipMcp.Tray.Mac;

/// <summary>
/// The few Objective-C runtime calls the menu bar icon needs. <c>objc_msgSend</c> must be
/// called with the exact signature of the target method, hence one overload per shape.
/// </summary>
[SupportedOSPlatform("macos")]
internal static unsafe partial class ObjC
{
    private const string Library = "/usr/lib/libobjc.A.dylib";
    private const string AppKitPath = "/System/Library/Frameworks/AppKit.framework/AppKit";

    private static readonly Lazy<nint> AppKit = new(() => NativeLibrary.Load(AppKitPath));

    /// <summary>NSSize / CGSize: two doubles, passed in floating point registers.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct Size(double Width, double Height);

    /// <summary>Loads AppKit, so its classes (NSApplication, NSStatusBar, ...) can be found.</summary>
    public static void EnsureAppKitLoaded() => _ = AppKit.Value;

    public static nint Class(string name) => objc_getClass(name);

    public static nint Selector(string name) => sel_registerName(name);

    public static nint Send(nint receiver, string selector) => objc_msgSend(receiver, Selector(selector));

    public static nint Send(nint receiver, string selector, nint argument) =>
        objc_msgSend(receiver, Selector(selector), argument);

    public static nint Send(nint receiver, string selector, nint first, nint second, nint third) =>
        objc_msgSend(receiver, Selector(selector), first, second, third);

    public static nint Send(nint receiver, string selector, long argument) =>
        objc_msgSend_long(receiver, Selector(selector), argument);

    public static nint Send(nint receiver, string selector, double argument) =>
        objc_msgSend_double(receiver, Selector(selector), argument);

    public static void Send(nint receiver, string selector, bool argument) =>
        objc_msgSend_bool(receiver, Selector(selector), argument ? (byte)1 : (byte)0);

    public static void Send(nint receiver, string selector, Size argument) =>
        objc_msgSend_size(receiver, Selector(selector), argument);

    public static long SendLong(nint receiver, string selector) => objc_msgSend_returnLong(receiver, Selector(selector));

    /// <summary>[NSApp nextEventMatchingMask:untilDate:inMode:dequeue:]</summary>
    public static nint NextEvent(nint application, ulong mask, nint untilDate, nint mode) =>
        objc_msgSend_nextEvent(application, Selector("nextEventMatchingMask:untilDate:inMode:dequeue:"), mask, untilDate, mode, 1);

    /// <summary>Creates an autoreleased NSString.</summary>
    public static nint String(string value)
    {
        var utf8 = Marshal.StringToCoTaskMemUTF8(value);
        try
        {
            return objc_msgSend(Class("NSString"), Selector("stringWithUTF8String:"), utf8);
        }
        finally
        {
            Marshal.FreeCoTaskMem(utf8);
        }
    }

    /// <summary>Creates an autoreleased NSData with a copy of the bytes.</summary>
    public static nint Data(ReadOnlySpan<byte> bytes)
    {
        fixed (byte* pointer = bytes)
        {
            return objc_msgSend_data(Class("NSData"), Selector("dataWithBytes:length:"), pointer, (nuint)bytes.Length);
        }
    }

    public static nint PushAutoreleasePool() => objc_autoreleasePoolPush();

    public static void PopAutoreleasePool(nint pool) => objc_autoreleasePoolPop(pool);

    /// <summary>Registers an NSObject subclass with one action method <c>name:(id)sender</c>.</summary>
    public static nint RegisterActionClass(string className, string selector, delegate* unmanaged<nint, nint, nint, void> implementation)
    {
        var existing = objc_getClass(className);
        if (existing != 0)
        {
            return existing;
        }

        var newClass = objc_allocateClassPair(objc_getClass("NSObject"), className, 0);
        class_addMethod(newClass, Selector(selector), (nint)implementation, "v@:@");
        objc_registerClassPair(newClass);
        return newClass;
    }

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getClass(string name);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_allocateClassPair(nint superclass, string name, nuint extraBytes);

    [LibraryImport(Library)]
    private static partial void objc_registerClassPair(nint objcClass);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool class_addMethod(nint objcClass, nint selector, nint implementation, string types);

    [LibraryImport(Library)]
    private static partial nint objc_autoreleasePoolPush();

    [LibraryImport(Library)]
    private static partial void objc_autoreleasePoolPop(nint pool);

    [LibraryImport(Library)]
    private static partial nint objc_msgSend(nint receiver, nint selector);

    [LibraryImport(Library)]
    private static partial nint objc_msgSend(nint receiver, nint selector, nint argument);

    [LibraryImport(Library)]
    private static partial nint objc_msgSend(nint receiver, nint selector, nint first, nint second, nint third);

    [LibraryImport(Library, EntryPoint = "objc_msgSend")]
    private static partial nint objc_msgSend_long(nint receiver, nint selector, long argument);

    [LibraryImport(Library, EntryPoint = "objc_msgSend")]
    private static partial nint objc_msgSend_double(nint receiver, nint selector, double argument);

    [LibraryImport(Library, EntryPoint = "objc_msgSend")]
    private static partial void objc_msgSend_bool(nint receiver, nint selector, byte argument);

    [LibraryImport(Library, EntryPoint = "objc_msgSend")]
    private static partial void objc_msgSend_size(nint receiver, nint selector, Size argument);

    [LibraryImport(Library, EntryPoint = "objc_msgSend")]
    private static partial long objc_msgSend_returnLong(nint receiver, nint selector);

    [LibraryImport(Library, EntryPoint = "objc_msgSend")]
    private static partial nint objc_msgSend_data(nint receiver, nint selector, byte* bytes, nuint length);

    [LibraryImport(Library, EntryPoint = "objc_msgSend")]
    private static partial nint objc_msgSend_nextEvent(nint receiver, nint selector, ulong mask, nint untilDate, nint mode, byte dequeue);
}
