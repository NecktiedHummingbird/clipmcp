# AGENTS.md

Guidance for AI coding agents working on **clipmcp**. Humans may find it useful too.

## What this is

clipmcp lets AI agents put content on the user's **system clipboard** via MCP and keeps a
searchable **history** that a small browser UI shows. One binary, two modes:

| Command | Purpose |
|---|---|
| `clipmcp serve` | MCP server on stdin/stdout. Started by the agent, **one process per agent session**. |
| `clipmcp ui [--port N] [--no-browser]` | Long-running local web UI (Kestrel, loopback only), opens the browser. |

All processes share one SQLite database in the data directory. There is no daemon and no IPC
besides the database.

Goals, in this order: **lightweight** (small Native AOT binary, fast start), **readable C#**,
**cross-platform** (Linux Wayland, Windows, macOS).

## Repository layout

```
clipmcp.slnx                    Solution (XML .slnx format, not .sln)
global.json                     SDK pin + Microsoft.Testing.Platform test runner
Directory.Build.props           Shared properties, default Version 0.0.0-dev
Directory.Packages.props        Central package versions (no versions in .csproj)
src/ClipMcp/
  Program.cs, Cli.cs            Entry point, subcommand dispatch
  AppInfo.cs, AppJsonContext.cs Version; source-generated JSON (AOT)
  Configuration/                AppPaths (data dir per OS), AppConfig (config.json + CLIPMCP_* env)
  Model/                        ClipEntry, NewClip, ClipSummary, HistoryQuery, ClipKind
  Storage/                      HistoryStore (SQLite), Schema, HistoryChangeMonitor
  Core/                         ClipService (copy/restore use cases), TitleGenerator, CopyRequest
  Clipboard/                    IClipboard + Wayland/Windows/macOS backends, CfHtml
  Imaging/                      PngImage (IHDR), PngDecoder (-> BGRA), Dib (CF_DIB)
  Mcp/                          McpServerCommand, ClipboardTools, SessionContext
  Ui/                           Web UI server pieces (loopback, request guard, SSE notifier, …)
  Tray/                         Tray icon abstraction (phase 2)
  wwwroot/index.html            The whole UI: one file, vanilla HTML/CSS/JS, embedded resource
tests/ClipMcp.Tests/            xUnit v3, mirrors the src folders
```

## Build, test, run

```sh
dotnet build clipmcp.slnx
dotnet test --solution clipmcp.slnx          # MTP runner (configured in global.json)
dotnet run --project src/ClipMcp -- serve
dotnet run --project src/ClipMcp -- ui
dotnet publish src/ClipMcp -c Release -r linux-x64 -o publish   # Native AOT
```

- .NET 10 SDK. Native AOT needs clang on Linux and must be built **on the target OS**
  (no cross-OS AOT).
- The AOT publish output is `clipmcp` + `libe_sqlite3.{so,dylib,dll}` (SQLite native library
  stays a separate file) + `clipmcp.dbg` (symbols; do not ship).
- **A publish must produce zero trim/AOT warnings.** Check after any dependency or
  reflection-related change.

### Testing without touching the real clipboard / data

- `CLIPMCP_DATA_DIR=/some/tmp/dir` redirects the database and config.
- Fake clipboard on Linux: put an executable `wl-copy` script first in `PATH` that writes stdin to a
  file, and set `WAYLAND_DISPLAY` to any value.
- MCP can be driven manually by writing JSON-RPC lines to `clipmcp serve`
  (`initialize` → `notifications/initialized` → `tools/list` / `tools/call`), or with
  `npx @modelcontextprotocol/inspector`.
- Unit tests use `FakeClipboard` (tests/ClipMcp.Tests/Core) and `TestPng` (builds real PNGs).

## Hard rules (things that break easily)

1. **Native AOT compatibility**
   - JSON only through `AppJsonContext` (source generation). Every type that is serialized —
     tool results, API responses, config — needs a `[JsonSerializable]` entry there.
   - P/Invoke with `[LibraryImport]` (source-generated), never `[DllImport]` with runtime marshalling.
   - No reflection-based discovery (`WithToolsFromAssembly` etc.). MCP tools are registered with
     `WithTools<ClipboardTools>(AppJsonContext.Default.Options)`.
   - Regexes via `[GeneratedRegex]`.
2. **stdout is the MCP channel in `serve` mode.** Never write to stdout there; logging goes to stderr.
   Child processes must not inherit our stdout (see `WaylandClipboard`: `wl-copy` forks a daemon
   that would keep the pipe open).
3. **Several processes share the database.** Keep WAL mode and the busy timeout; keep write
   transactions short; never assume a single writer. Schema changes: bump `Schema.Version`
   and add a migration (the version lives in `PRAGMA user_version`).
4. **The UI is reachable by any local process and any browser tab.** Keep `LocalRequestGuard`
   (loopback Host check against DNS rebinding, Origin check for POST/DELETE). Bind only to loopback.
5. **Set the clipboard first, then record the entry.** Failed copies must not appear in the history.
   Restoring an entry does not create a new entry; it updates `last_used_at`.
6. Expected errors that the agent should read are thrown as `InvalidCopyRequestException` /
   `ClipboardException` and converted to `McpException` in `ClipboardTools`.

## Platform notes

| Platform | Backend | Formats |
|---|---|---|
| Linux | `wl-copy` (wl-clipboard), Wayland only | one MIME type per call: `text/plain;charset=utf-8`, `text/html` (no plain fallback yet), `image/png` |
| Windows | Win32 `user32`/`kernel32` | `CF_UNICODETEXT`, `HTML Format` (CF_HTML byte offsets, see `CfHtml`), `PNG` + `CF_DIB` |
| macOS | NSPasteboard via `objc_msgSend` | `public.utf8-plain-text`, `public.html`, `public.png` |

Windows and macOS backends cannot be exercised on the Linux dev machine; CI builds and tests on all
three OSes. Be extra careful with interop signatures (e.g. ObjC `BOOL` is one byte → mask `& 0xFF`).

Images: PNG only (no image library on purpose). `PngDecoder` supports 8-bit, non-interlaced PNGs;
others are still copied as PNG, just without the Windows `CF_DIB` fallback.

## MCP surface

Tools (names are part of the public contract — do not rename casually):

- `copy_to_clipboard(text?, html?, imagePath?, imageBase64?, title?, agent?, session?)`
- `list_history(query?, limit=20, currentSessionOnly=false, agent?, pinnedOnly=false)`
- `restore_from_history(id)`

Agent name = `clientInfo.name` from the MCP handshake. Session = `CLAUDE_CODE_SESSION_ID`
(set by Claude Code for child processes) or a random id per server process. Both can be overridden
per call.

## Configuration

`config.json` in the data directory (comments and trailing commas allowed), overridden by env:

| Key | Env | Default |
|---|---|---|
| `maxEntries` (unpinned entries kept) | `CLIPMCP_MAX_ENTRIES` | 500 |
| `maxEntryBytes` | `CLIPMCP_MAX_ENTRY_BYTES` | 10 MiB |
| `uiPort` | `CLIPMCP_UI_PORT` | 47821 |

Data directory: `$XDG_DATA_HOME/clipmcp` or `~/.local/share/clipmcp` (Linux),
`~/Library/Application Support/clipmcp` (macOS), `%LOCALAPPDATA%\clipmcp` (Windows);
override with `CLIPMCP_DATA_DIR`.

## Code style

- Readability over cleverness; the owner reads the code. Short XML doc comments explaining *why*.
- File-scoped namespaces, nullable enabled, `.editorconfig` in the repo root.
- Records for data, small static helpers for pure logic (easy to unit test), platform code behind
  `[SupportedOSPlatform]`.
- New dependencies only if clearly worth it (binary size, AOT compatibility). Versions go into
  `Directory.Packages.props`.
- Code, comments, commit messages and UI texts in **English**.

## Git and releases

- Default branch is `main`. Commits are GPG-signed (configured by the owner).
- Many **small, logical commits**; each must build and pass the tests.
- Commit messages: imperative subject line, body explains what/why.
  **No `Co-Authored-By` trailers and no references to AI agents or sessions.**
- Do not push; the owner manages the remote.
- Releases: pushing a tag `v{Major}.{Minor}.{Patch}[-suffix]` that points at a commit on `main`
  triggers the release workflow (AOT builds for linux-x64, linux-arm64, win-x64, osx-arm64 and a
  GitHub release; a `-suffix` makes it a pre-release). CI runs on pushes to `main` and on PRs.

License: MIT (`LICENSE`); it is shipped inside every release archive.

## Roadmap / not done yet

- Tray icon (phase 2): `Tray/ITrayIcon` exists with a null implementation. Planned: Linux
  StatusNotifierItem over D-Bus (`Tmds.DBus.Protocol`), Windows `Shell_NotifyIcon`, macOS
  `NSStatusBar`. Menu: open history, recent entries, autostart toggle, quit.
- Wayland: offering HTML and plain text at the same time needs an own data-control client.
- X11 is not supported.
- macOS signing/notarization of release binaries.
