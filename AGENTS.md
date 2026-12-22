# AGENTS.md

Guidance for AI coding agents working on **clipmcp**. Humans may find it useful too.

## What this is

clipmcp lets AI agents put content on the user's **system clipboard** via MCP and keeps a
searchable **history** that a small browser UI shows. One binary, several roles:

| Command | Role |
|---|---|
| `clipmcp host [--port N] [--open]` | **Host**: long-running. Owns the clipboard (on every OS), is the only writer of the history DB, serves the web UI (loopback TCP) and the IPC API (Unix socket), shows the tray icon. |
| `clipmcp serve` | **Satellite**: MCP server on stdin/stdout, started by the agent, one process per agent session. A thin proxy: forwards every tool call to the host over the socket. No clipboard code, no DB access. |
| `clipmcp ui` | Opens the history in the browser; starts the host in the background if it is not running. |
| `clipmcp status` / `stop` | Ask / stop the host via IPC. |
| `clipmcp autostart on\|off\|status` | Login autostart of the host (XDG autostart, HKCU Run, LaunchAgent). |

Why a host: Wayland has no clipboard storage — the owner must stay alive and serve the data on
every paste. Closing the host (Ctrl+C, `clipmcp stop`, tray "Quit") deliberately disables
the clipboard function. If the host is missing, satellites return a tool error telling the agent to
ask the user; the `start_host` tool may only be called with the user's consent.

Goals, in this order: **lightweight** (small Native AOT binary, fast start, no external tools),
**readable C#**, **cross-platform** (Linux Wayland, Windows, macOS).

## Repository layout

```
clipmcp.slnx                    Solution (XML .slnx format, not .sln)
global.json                     SDK pin + Microsoft.Testing.Platform test runner
Directory.Build.props           Shared properties, default Version 0.0.0-dev
Directory.Packages.props        Central package versions (no versions in .csproj)
src/ClipMcp/
  Program.cs, Cli.cs            Entry point (on macOS: keeps the main thread for AppKit), subcommand dispatch
  AppInfo.cs, AppJsonContext.cs Version; source-generated JSON (AOT)
  Configuration/                AppPaths (data dir, socket, lock, log), AppConfig (config.json + CLIPMCP_* env)
  Model/                        ClipEntry, NewClip, ClipSummary, HistoryQuery, ClipKind
  Storage/                      HistoryStore (SQLite), Schema, HistoryChangeMonitor
  Core/                         ClipService (copy/restore use cases, runs in the host), TitleGenerator, CopyRequest
  Clipboard/                    IClipboard; Windows/macOS backends; LinuxClipboard (data-control → wl-copy fallback);
    Wayland/                    Pure C# Wayland client: wire format, connection, DataControlClipboard
  Imaging/                      PngImage (IHDR), PngDecoder (-> BGRA), PngEncoder (tray icon on macOS), Dib (CF_DIB)
  Service/                      Host: HostApp (Kestrel, listeners, guard), HostCommand, IpcEndpoints,
                                HostClient/HostLauncher (used by satellites and CLI), HostLock, Autostart, SelfCommand
  Mcp/                          Satellite: McpServerCommand, ClipboardTools (proxy + start_host), SessionContext
  Ui/                           Web UI pieces (endpoints, loopback, request guard, SSE notifier, browser launcher)
  Tray/                         ITrayIcon, TrayController (menu), IconSvg (reads assets/icon.svg),
                                TrayIconArt (rasterizes it, platform byte orders), TrayLabels
    Linux/                      StatusNotifierItem + com.canonical.dbusmenu over D-Bus (Tmds.DBus.Protocol)
    Windows/                    Shell_NotifyIcon, hidden window + message loop thread
    Mac/                        NSStatusItem via ObjC runtime, MacMainThread (main-thread loop)
  wwwroot/index.html            The whole UI: one file, vanilla HTML/CSS/JS, embedded resource
tests/ClipMcp.Tests/            xUnit v3, mirrors the src folders
assets/icon.svg                 The icon: source of truth, embedded and rasterized at runtime (IconSvg)
```

## Build, test, run

```sh
dotnet build clipmcp.slnx
dotnet test --solution clipmcp.slnx          # MTP runner (configured in global.json)
dotnet run --project src/ClipMcp -- host --open
dotnet run --project src/ClipMcp -- serve
dotnet publish src/ClipMcp -c Release -r linux-x64 -o publish   # Native AOT
```

- .NET 11 SDK. Native AOT needs clang on Linux and must be built **on the target OS**.
- AOT output: `clipmcp` + `libe_sqlite3.{so,dylib}`/`e_sqlite3.dll` (separate native library) +
  symbols (`.dbg`/`.pdb`/`.dSYM`, not shipped).
- **A publish must produce zero trim/AOT warnings.** CI builds with `-warnaserror`; check locally with
  `dotnet build clipmcp.slnx -c Release -warnaserror` (the whole solution: tests are analyzed too,
  e.g. CA1416 for a test calling into a `[SupportedOSPlatform]` class).

### Testing without touching the real setup

- `CLIPMCP_DATA_DIR=/tmp/x` redirects DB, config, socket, lock and log; `CLIPMCP_UI_PORT` avoids
  clashing with a running host. `XDG_CONFIG_HOME=/tmp/y` keeps autostart tests away from the real config.
- `HostIntegrationTests` starts a real host (Kestrel + Unix socket) in-process with `FakeClipboard`.
- MCP can be driven by writing JSON-RPC lines to `clipmcp serve`
  (`initialize` → `notifications/initialized` → `tools/list` / `tools/call`), or with
  `npx @modelcontextprotocol/inspector`. A satellite needs a running host.
- `CLIPMCP_WAYLAND_DEBUG=1` traces every Wayland message (`-> id.opcode`, `<- id.opcode`) on stderr.
- `CLIPMCP_NO_TRAY=1` starts the host without tray icon.
- The Linux tray can be inspected and clicked with `busctl --user` on `org.kde.StatusNotifierItem-<pid>-1`
  (`get-property ... /StatusNotifierItem org.kde.StatusNotifierItem IconPixmap`,
  `call ... /MenuBar com.canonical.dbusmenu GetLayout iias 0 -- -1 0`, `... Event isvu <id> clicked s "" 0`).
- Note: tests against the real Wayland clipboard overwrite the user's clipboard.

## Hard rules (things that break easily)

1. **Native AOT compatibility**
   - JSON only through `AppJsonContext` (source generation). Every serialized type — tool results,
     API/IPC models, config — needs a `[JsonSerializable]` entry. Use the `JsonTypeInfo` overloads
     (e.g. `TypedResults.Json(value, AppJsonContext.Default.X)`).
   - P/Invoke with `[LibraryImport]`, never `[DllImport]`. `"libc"` resolves on Linux and macOS.
   - No reflection-based discovery; MCP tools via `WithTools<ClipboardTools>(AppJsonContext.McpOptions)`.
   - Regexes via `[GeneratedRegex]`.
   - MCP tool results use `AppJsonContext.McpOptions` (relaxed encoder: umlauts stay readable, saves
     tokens); UI/IPC keep the strict default. Emoji are escaped either way (System.Text.Json limitation).
     Static members of `AppJsonContext` must initialize lazily — the generated `Default` is not ready
     during static field initialization.
2. **stdout is the MCP channel in `serve` mode.** Never write to stdout there; logging goes to stderr.
   Child processes must not inherit it (`HostLauncher` redirects all std streams; the detached
   host calls `setsid()` and logs to `host.log`).
3. **Separate listeners, separate APIs** (`HostApp`): `/ipc/*` only via the Unix socket, the UI and
   `/api/*` only via loopback TCP. A socket connection is recognised by `Connection.LocalIpAddress == null`.
   Keep `LocalRequestGuard` (loopback Host check, Origin check for POST/DELETE) and the CSP.
   The data directory is 0700, the socket 0600.
4. **The host is the only writer of the history.** `HistoryStore` still uses WAL + busy timeout
   (harmless, and tests use several instances). Schema changes: bump `Schema.Version` and add a migration.
5. **Set the clipboard first, then record the entry.** Restoring does not create a new entry; it
   updates `last_used_at`.
6. Expected errors: `InvalidCopyRequestException` / `ClipboardException` in the host become IPC error
   responses (`ErrorResponse`), `HostRequestException` / `HostNotRunningException` in the satellite,
   and finally `McpException` with a readable message for the agent.
7. **IPC is versioned** (`/ipc/v1`). Breaking changes need a new version; a satellite talking to an
   older host gets a clear "restart the host" message.

## Wayland notes

- `DataControlClipboard` speaks `ext_data_control_manager_v1` (preferred; the owner's KDE offers only
  this) or `zwlr_data_control_manager_v1` (identical opcodes). One source offers all MIME types
  (`ClipboardMimeTypes`): HTML + text names (`text/plain;charset=utf-8`, `text/plain`, `UTF8_STRING`,
  `STRING`, `TEXT`), or `image/png`.
- Object ids are allocated sequentially and never reused — the compositor rejects gaps.
  Handlers stay registered until `wl_display.delete_id`, so late events and their fds are consumed.
- **KWin sends `cancelled` twice** for a replaced source; destroy it only once.
- Klipper fetches the content right after every copy (several `send` events) — expected.
- No data-control (GNOME): `LinuxClipboard` falls back to `wl-copy` if installed.

## Tray notes

- The icon comes from `assets/icon.svg` only. `IconSvg` supports a deliberate subset: `<rect>` with
  plain-number `x`, `y`, `width`, `height`, `rx` and `fill` (`#rgb`/`#rrggbb`), in document order;
  `data-template="transparent"` cuts a shape out of the black macOS template image. Anything else
  throws (and `IconSvgTests` fails). Extend the parser rather than adding an image library.

- `TrayController` builds the menu (pure, tested) and rebuilds it on every history change
  (`ChangeNotifier`) and after toggling autostart. Actions run on the thread pool, never on the
  tray's UI thread; failures are logged, not thrown.
- Linux: every menu version gets fresh dbusmenu item ids, so a click on a stale menu cannot hit
  another entry. Labels are escaped (`_` → `__`); on Windows `&` → `&&` (`TrayLabels`).
  No StatusNotifierWatcher (GNOME without extension) → `ShowAsync` returns false, host runs without tray.
- macOS: AppKit must run on the main thread. `Program` runs the command via `MacMainThread.Run`,
  which serves posted work and, once the status item exists, pumps NSApplication events.
  Never block the main thread on work that itself needs the main thread.
- Windows: the window procedure is a static `[UnmanagedCallersOnly]` method; exceptions must
  not escape into Win32 (same for the macOS action method).
- Windows and macOS trays are compile-tested on Linux only; verify on the real OS when changing them.

## Notification notes

- `ClipService.Copied` (agent copies only, not restores) → `CopyNotifications` (pure, tested): only
  titles, never content; copies within 10 s update one notification ("3 entries copied").
  A click opens the history with the newest entry selected (`UiLinks.Entry`, `#entry=<id>`, read
  by the page like `#settings`). Texts in `NotificationTexts` (en/de, same language as the tray).
- Linux: `FreedesktopNotifier`, org.freedesktop.Notifications on its own D-Bus connection
  (works without a tray), `replaces_id` for grouping, `ActionInvoked` "default" = click, icon as
  `image-data` hint, body markup escaped.
- Windows: `WindowsTray` implements `IDesktopNotifier` (`NIF_INFO` balloon, shown as a toast;
  `NIN_BALLOONUSERCLICK` = click), so no notifications without the tray icon.
- macOS: not supported on purpose (needs a signed app bundle); the settings switch is hidden there.

## Platform notes

| Platform | Backend | Formats |
|---|---|---|
| Linux | own Wayland data-control client (fallback `wl-copy`) | `text/plain` & aliases, `text/html` + text fallback, `image/png` |
| Windows | Win32 `user32`/`kernel32` | `CF_UNICODETEXT`, `HTML Format` (CF_HTML byte offsets, `CfHtml`), `PNG` + `CF_DIB` |
| macOS | NSPasteboard via `objc_msgSend` | `public.utf8-plain-text`, `public.html`, `public.png` |

Windows and macOS code cannot be run on the Linux dev machine; CI builds and tests on all three.
Be careful with interop signatures (e.g. ObjC `BOOL` is one byte → mask `& 0xFF`).
Images are PNG only (no image library on purpose).

## MCP surface

Tools (part of the public contract — do not rename casually):

- `copy_to_clipboard(text?, html?, imagePath?, imageBase64?, title?, agent?, session?, sessionName?)` —
  relative `imagePath` is resolved in the satellite's working directory before forwarding.
- `list_history(query?, limit=20, currentSessionOnly=false, agent?, pinnedOnly=false)`
- `restore_from_history(id)`
- `start_host()` — only with the user's consent (stated in the description and server instructions).

Agent = `clientInfo.name` from the MCP handshake. Session = `CLAUDE_CODE_SESSION_ID` (set by Claude
Code for child processes) or a random id per satellite process. Both can be overridden per call.
Claude Code passes no session *name* to MCP servers, so names live in the `sessions` table (schema v2):
shown is `coalesce(user_name, agent_name, auto_name)` — the user's (UI, `POST /api/sessions/rename`),
the agent's (`sessionName`, kept until replaced), or the automatic one (`SessionNames.Automatic`:
working folder + local time of the first copy). A session row outlives its entries for
`emptySessionDays` (schema v3: `empty_since`, set by `HistoryStore.SweepEmptySessions` after every
deletion and hourly by `EmptySessionSweeper`, cleared when the session gets a new entry), so a name
the user gave survives deleting the entries while the agent keeps copying in that session.

## Configuration

`config.json` in the data directory (comments and trailing commas allowed), overridden by env:

| Key | Env | Default |
|---|---|---|
| `maxEntries` (unpinned entries kept) | `CLIPMCP_MAX_ENTRIES` | 500 |
| `maxEntryBytes` | `CLIPMCP_MAX_ENTRY_BYTES` | 10 MiB |
| `language` | `CLIPMCP_LANGUAGE` | not set: browser language (UI) / system language (tray), English fallback |
| `emptySessionDays` (forget sessions without entries) | `CLIPMCP_EMPTY_SESSION_DAYS` | 30; 0 = right away, -1 = never (the UI offers up to 365) |
| `notifications` (desktop notification when an agent copies) | `CLIPMCP_NOTIFICATIONS` (1/0, true/false, on/off) | true; Linux and Windows only |
| `uiPort` | `CLIPMCP_UI_PORT` | not set: 47821 preferred, any free port if taken (same port on `::1` and `127.0.0.1`). Set (also `--port`): used strictly, host refuses to start if taken. Clients get the current URL from the host (`InfoResponse.UiUrl`), never assume the port. |

The settings page (`GET/PUT /api/settings`, `SettingsService`) saves `config.json` (comments in it are
lost) and applies values live: `HistoryStore.MaxEntries` and `EmptySessionRetention` + `Prune()`, `ClipService.MaxEntryBytes`,
autostart via `IAutostartSwitch`, `SettingsService.Changed` → tray menu refresh. A new port only
reports `restartRequired`. Settings set by environment variables are read-only there.

Data directory: `$XDG_DATA_HOME/clipmcp` or `~/.local/share/clipmcp` (Linux),
`~/Library/Application Support/clipmcp` (macOS), `%LOCALAPPDATA%\clipmcp` (Windows);
override with `CLIPMCP_DATA_DIR`. Files: `history.db`, `config.json`, `host.sock`, `host.lock`, `host.log`.

## Languages (en, de)

- English is the default and the fallback for every missing text. Add new texts in **both** languages.
- Web UI: `TEXTS` dictionary in `index.html`, `t(key, vars)`, static markup via `data-i18n`,
  `data-i18n-title`, `data-i18n-placeholder`, `data-i18n-aria-label`. Language = setting, else
  `navigator.languages`, else English.
- Tray: `TrayTexts`; language = setting, else `SystemLanguage.Detect()` (POSIX locale variables,
  `GetUserDefaultUILanguage`, `NSLocale` on macOS). `InvariantGlobalization` is on, so never rely on `CultureInfo`.
- Not translated on purpose: MCP tool descriptions and results (read by agents), CLI output, logs,
  API error messages.

## Code style

- Readability over cleverness; the owner reads the code. Short XML doc comments explaining *why*.
- File-scoped namespaces, nullable enabled, `.editorconfig` in the repo root.
- Records for data, small static helpers for pure logic (easy to unit test), platform code behind
  `[SupportedOSPlatform]` — keep pure helpers out of platform-attributed classes (CA1416 is an error in CI).
- New dependencies only if clearly worth it (binary size, AOT compatibility). Versions go into
  `Directory.Packages.props`.
- Code, comments and commit messages in **English**; user-visible UI texts in English and German (see above).

## Git and releases

- Default branch is `main`. Commits are GPG-signed (configured by the owner).
- Many **small, logical commits**; each must build and pass the tests.
- Commit messages: imperative subject line, body explains what/why.
  **No `Co-Authored-By` trailers and no references to AI agents or sessions.**
- Do not push; the owner manages the remote.
- Keep this file up to date when you learn something agents need; `CLAUDE.md` only points here.
- Releases: pushing a tag `v{Major}.{Minor}.{Patch}[-suffix]` that points at a commit on `main`
  triggers the release workflow (AOT builds for linux-x64, linux-arm64, win-x64, osx-arm64 and a
  GitHub release with SHA256SUMS; a `-suffix` makes it a pre-release). CI runs on pushes to `main`
  and on PRs. Hosted macOS arm64 runners are often short: GitHub cancels a job after ~15 minutes in
  the queue ("not acquired by Runner"). `retry.yml` (`.github/scripts/retry-runner-shortage.sh`)
  re-runs such CI/Release runs up to 4 attempts in total; runs with real failures are left alone.
- NuGet (`dnx NecktiedHummingbird.clipmcp`): .NET tool of package type `DotnetTool;McpServer`.
  `dotnet pack -r <rid>` builds the Native AOT package of one platform (on that OS, in the release
  matrix); `dotnet pack` without `-r` the main package that only names them (needs
  `-p:RuntimeIdentifiers=...` for restore). `.mcp/server.json` gets the version at pack time;
  nuget.org shows `docs/nuget/README.md` (no relative images there). Debug symbols are left out
  of packages. Run from the package cache, the version is part of the path, so `Autostart` writes
  `<dotnet> dnx NecktiedHummingbird.clipmcp --yes -- host --detached` instead (`DnxInstall`).
  The `nuget` release job pushes with Trusted Publishing (`NuGet/login`, variable `NUGET_USER`),
  platform packages first.
- WinGet: package `NecktiedHummingbird.clipmcp` in microsoft/winget-pkgs, a portable ZIP with
  `ArchiveBinariesDependOnPath: true` (the package folder goes on the PATH, so `e_sqlite3.dll` is
  found). The Windows ZIP is **flat**: the manifest names `clipmcp.exe` by a fixed path. The
  `winget` job of the release workflow runs `wingetcreate update` for stable releases and opens
  the pull request. It needs the repository variable `WINGET_PACKAGE_ID` and the secret
  `WINGET_TOKEN` (classic token with `public_repo`; fine-grained tokens cannot open pull requests
  in repositories you are not a member of). When the token expires, only that job fails: create
  a new one and `gh secret set WINGET_TOKEN`. By hand on Windows:
  `wingetcreate update NecktiedHummingbird.clipmcp --version X.Y.Z --urls <zip url> --submit`.

License: MIT (`LICENSE`); it is shipped inside every release archive.

## Roadmap / not done yet

- Windows: the host is a console app; a detached/autostarted host calls `FreeConsole()` (brief
  window flash). It should become a proper GUI-subsystem process while keeping CLI output.
- macOS: a left click opens the menu (no separate "activate" action).
- GNOME without `wl-copy` (would need the focus-surface trick).
- X11 is not supported. macOS signing/notarization of release binaries.
