using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ClipMcp.Clipboard;

/// <summary>
/// macOS clipboard (NSPasteboard) through the Objective-C runtime, without any binding library.
/// Equivalent Objective-C:
/// <code>
/// NSPasteboard *pb = [NSPasteboard generalPasteboard];
/// [pb clearContents];
/// [pb setString:html forType:@"public.html"];
/// [pb setString:text forType:@"public.utf8-plain-text"];
/// </code>
/// The pasteboard keeps the content after our process exits.
/// </summary>
[SupportedOSPlatform("macos")]
public sealed partial class MacClipboard : IClipboard
{
    private const string ObjCLibrary = "/usr/lib/libobjc.A.dylib";
    private const string AppKitPath = "/System/Library/Frameworks/AppKit.framework/AppKit";

    private const string TypeText = "public.utf8-plain-text";
    private const string TypeHtml = "public.html";
    private const string TypePng = "public.png";

    private static readonly Lazy<nint> AppKit = new(() => NativeLibrary.Load(AppKitPath));

    public Task SetAsync(ClipboardPayload payload, CancellationToken cancellationToken = default)
    {
        if (payload is { Png: null, Html: null, Text: null })
        {
            throw new ArgumentException("The payload is empty.", nameof(payload));
        }

        _ = AppKit.Value; // NSPasteboard lives in AppKit, which must be loaded before objc_getClass finds it.

        var pool = objc_autoreleasePoolPush();
        try
        {
            var pasteboard = Send(Class("NSPasteboard"), Selector("generalPasteboard"));
            Send(pasteboard, Selector("clearContents"));

            var ok = true;
            if (payload.Png is { } png)
            {
                ok &= SetData(pasteboard, png, TypePng);
            }
            else
            {
                if (payload.Html is { } html)
                {
                    ok &= SetString(pasteboard, html, TypeHtml);
                }

                if (payload.Text is { } text)
                {
                    ok &= SetString(pasteboard, text, TypeText);
                }
            }

            if (!ok)
            {
                throw new ClipboardException("NSPasteboard rejected the content.");
            }
        }
        finally
        {
            objc_autoreleasePoolPop(pool);
        }

        return Task.CompletedTask;
    }

    private static bool SetString(nint pasteboard, string value, string type) =>
        IsYes(Send(pasteboard, Selector("setString:forType:"), NSString(value), NSString(type)));

    private static unsafe bool SetData(nint pasteboard, byte[] bytes, string type)
    {
        nint data;
        fixed (byte* pointer = bytes)
        {
            // dataWithBytes:length: copies the bytes.
            data = Send(Class("NSData"), Selector("dataWithBytes:length:"), (nint)pointer, (nuint)bytes.Length);
        }

        return IsYes(Send(pasteboard, Selector("setData:forType:"), data, NSString(type)));
    }

    /// <summary>Creates an autoreleased NSString (copied from the UTF-8 buffer).</summary>
    private static nint NSString(string value)
    {
        var utf8 = Marshal.StringToCoTaskMemUTF8(value);
        try
        {
            return Send(Class("NSString"), Selector("stringWithUTF8String:"), utf8);
        }
        finally
        {
            Marshal.FreeCoTaskMem(utf8);
        }
    }

    /// <summary>BOOL is a single byte; the rest of the return register is undefined.</summary>
    private static bool IsYes(nint result) => (result & 0xFF) != 0;

    private static nint Class(string name) => objc_getClass(name);

    private static nint Selector(string name) => sel_registerName(name);

    [LibraryImport(ObjCLibrary, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getClass(string name);

    [LibraryImport(ObjCLibrary, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(ObjCLibrary)]
    private static partial nint objc_autoreleasePoolPush();

    [LibraryImport(ObjCLibrary)]
    private static partial void objc_autoreleasePoolPop(nint pool);

    // objc_msgSend must be called with the exact signature of the target method,
    // so there is one declaration per argument list we use.
    [LibraryImport(ObjCLibrary, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector);

    [LibraryImport(ObjCLibrary, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector, nint argument);

    [LibraryImport(ObjCLibrary, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector, nint argument1, nint argument2);

    [LibraryImport(ObjCLibrary, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector, nint bytes, nuint length);
}
