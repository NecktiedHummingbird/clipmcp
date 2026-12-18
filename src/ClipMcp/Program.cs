using ClipMcp.Tray.Mac;

if (OperatingSystem.IsMacOS())
{
    // AppKit (the menu bar icon) needs the main thread: run the command elsewhere and serve it here.
    return MacMainThread.Run(() => ClipMcp.Cli.RunAsync(args)).GetAwaiter().GetResult();
}

return await ClipMcp.Cli.RunAsync(args);
