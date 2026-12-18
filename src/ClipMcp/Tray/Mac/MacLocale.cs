using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using ClipMcp.Configuration;

namespace ClipMcp.Tray.Mac;

/// <summary>The first preferred language from macOS ([NSLocale preferredLanguages]).</summary>
[SupportedOSPlatform("macos")]
internal static class MacLocale
{
    public static string? PreferredLanguage()
    {
        var pool = ObjC.PushAutoreleasePool();
        try
        {
            ObjC.EnsureAppKitLoaded(); // also loads Foundation
            var languages = ObjC.Send(ObjC.Class("NSLocale"), "preferredLanguages");
            var count = languages == 0 ? 0 : ObjC.SendLong(languages, "count");
            for (long i = 0; i < count; i++)
            {
                var name = ObjC.Send(languages, "objectAtIndex:", i);
                var utf8 = ObjC.Send(name, "UTF8String");
                if (AppConfig.NormalizeLanguage(Marshal.PtrToStringUTF8(utf8)) is { } language)
                {
                    return language;
                }
            }

            return null;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
        finally
        {
            ObjC.PopAutoreleasePool(pool);
        }
    }
}
