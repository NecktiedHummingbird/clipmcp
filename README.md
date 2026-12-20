<img src="assets/icon.svg" alt="" width="64" align="right">

# clipmcp

**Clipboard for AI agents, with history.** An [MCP](https://modelcontextprotocol.io) server that lets
agents such as Claude Code put text, rich text (HTML) and images on your system clipboard,
plus a lightweight browser UI to search the history and copy any entry again.

- **Cross-platform:** Linux (Wayland), Windows, macOS
- **Lightweight:** one Native AOT binary (~20 MB) plus the SQLite library, no runtime needed;
  the UI is a single HTML page in your browser
- **History with context:** title, content, time, agent and session of every copy
- **No extra tools:** talks to the Wayland compositor, Win32 and AppKit directly
- **Local only:** data stays in a SQLite file on your machine; the UI listens on loopback only

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/screenshots/history-dark.png">
  <img src="docs/screenshots/history-light.png" alt="The history UI: a list of copied entries with agent and session, and an HTML entry shown rendered">
</picture>

## How it works

```
 agent ──stdio──▶ clipmcp serve ─┐
 agent ──stdio──▶ clipmcp serve ─┼─ Unix socket ─▶ clipmcp host ──▶ system clipboard
 agent ──stdio──▶ clipmcp serve ─┘                      │   └──────▶ history (SQLite)
                                                        └─ loopback HTTP ─▶ history UI in your browser
```

- **`clipmcp host`** runs in the background (start it once, or at login). It owns the clipboard,
  keeps the history, serves the UI and shows the tray icon. On Wayland the content only stays pasteable while the
  host runs, because Wayland has no clipboard storage of its own.
- **`clipmcp serve`** is what you register in your agent. One small process per agent session
  that forwards everything to the host. If the host is not running, the agent is told to ask
  you; with your consent it can start it with the `start_host` tool.

## Install

### Let your agent install it

Paste this prompt into Claude Code or another coding agent; it sets everything up and checks it:

```text
Install clipmcp for me (https://github.com/NecktiedHummingbird/clipmcp), the MCP server that
lets you put text, HTML and images on my clipboard. Read the README there first.

1. Check whether the .NET SDK 10 or later is installed (`dotnet --version`).
   - If it is: use dnx. If the `dnx` command is missing, use `dotnet dnx` everywhere instead.
   - If it is not: on Windows install with WinGet; otherwise ask me whether to install the
     .NET SDK or to use the release archive for my platform.
2. Register `serve` as an MCP server for yourself, for all my projects (in Claude Code:
   `claude mcp add --scope user`). With dnx the command is
   `dnx NecktiedHummingbird.clipmcp --yes -- serve`.
3. Turn on the autostart (`autostart on`) and start the host now (`ui`, opens the history
   in my browser).
4. Check with `status` that the host runs. Tell me if I need to restart you to load the new
   MCP server, and what you changed.
```

### Install it yourself

**With dnx (all platforms, needs the .NET SDK 10 or later):** nothing to install. `dnx` downloads
clipmcp from [NuGet](https://www.nuget.org/packages/NecktiedHummingbird.clipmcp) on first use and
runs the newest release; the package contains the same Native AOT builds as the archives. Register
it with your agent as shown [below](#use-with-an-agent), and turn on the autostart once:

```sh
dnx NecktiedHummingbird.clipmcp --yes -- autostart on
dnx NecktiedHummingbird.clipmcp --yes -- ui      # starts the host now and opens the history
```

The login entry runs `dnx` too, so it always starts the newest release. Some Linux SDK packages
(e.g. Arch) do not ship the `dnx` shortcut; use `dotnet dnx` instead.

**Windows (WinGet):**

```powershell
winget install NecktiedHummingbird.clipmcp
```

Before `winget upgrade`, stop the host (`clipmcp stop`), because Windows does not replace a
running program. Before `winget uninstall`, turn off the autostart (`clipmcp autostart off`).

**Manual install (all platforms):** download the archive for your platform from the
[releases](../../releases), unpack it and put the folder somewhere permanent
(e.g. `~/.local/opt/clipmcp`). Keep `clipmcp` and the `*sqlite3*` library together.

Start the host and let it start at login:

```sh
clipmcp host &              # or: clipmcp ui (starts the host and opens the history)
clipmcp autostart on
```

**Linux:** Wayland sessions only. clipmcp uses the data-control protocol, which KDE Plasma,
Sway, Hyprland and other wlroots-based compositors provide. GNOME does not; there clipmcp falls
back to `wl-copy` from [wl-clipboard](https://github.com/bugaevc/wl-clipboard), so install that
package on GNOME.

**macOS:** prefer [dnx](#install). The archives are not notarized, so macOS blocks a downloaded
binary; files that `dnx` fetches from NuGet are not marked as downloaded from the internet and
should start without that. With an archive, remove the quarantine flag after unpacking:
`xattr -d com.apple.quarantine clipmcp libe_sqlite3.dylib`.

## Use with an agent

Register `clipmcp serve` as an MCP server (stdio). For Claude Code:

```sh
# installed with WinGet or from an archive
claude mcp add --scope user clipmcp -- /path/to/clipmcp serve     # WinGet: just `clipmcp serve`

# with dnx
claude mcp add --scope user clipmcp -- dnx NecktiedHummingbird.clipmcp --yes -- serve
```

Other MCP clients use the usual JSON configuration:

```json
{
  "mcpServers": {
    "clipmcp": { "command": "/path/to/clipmcp", "args": ["serve"] }
  }
}
```

With dnx, the command is `dnx` and the package goes first:

```json
{
  "mcpServers": {
    "clipmcp": { "command": "dnx", "args": ["NecktiedHummingbird.clipmcp", "--yes", "--", "serve"] }
  }
}
```

`--yes` lets dnx download without asking (an MCP client cannot answer). To stay on one release,
write `NecktiedHummingbird.clipmcp@0.3.0`. After an update, restart the host
(`dnx NecktiedHummingbird.clipmcp --yes -- stop`, or Quit in the tray) so the host runs the new
release as well.

`dnx` not found? Some Linux SDK packages (e.g. Arch) ship only `dotnet`. Use `dotnet dnx`
instead, in the MCP configuration too: command `dotnet`, arguments starting with `dnx`.

Then just ask: *"Copy the command to my clipboard"*, *"Put that table on the clipboard as HTML
so I can paste it into an e-mail"*, *"Copy the screenshot.png"*.

### Tools

| Tool | What it does |
|---|---|
| `copy_to_clipboard` | Copies `text`, `html` (optionally with `text` as plain-text fallback) or a PNG image (`imagePath` or `imageBase64`), with an optional `title`. |
| `list_history` | Lists recent entries; search with `query`, filter with `currentSessionOnly`, `agent`, `pinnedOnly`. |
| `restore_from_history` | Puts an entry (by `id`) on the clipboard again. |
| `start_host` | Starts the host in the background. Agents are told to call it only after asking you. |

Agent and session are detected automatically (the MCP client name; Claude Code's session id or
one id per server process) and can be overridden per call.

Sessions get readable names, because ids like `1e05468d-…` are hard to filter by. Agents are asked
to pass a short `sessionName` (the session's topic) on their first copy. Without one, the name is
the working folder and the time of the first copy, e.g. `clipboard-mcp · 2026-12-18 09:52`.
Rename a session in the history UI with ✎ next to its name; your name always wins.

## Commands

| Command | |
|---|---|
| `clipmcp host [--port N] [--open]` | Run the host in the foreground (Ctrl+C stops it). `--port` fixes the UI port. |
| `clipmcp ui` | Open the history in the browser; starts the host in the background if needed. |
| `clipmcp status` / `clipmcp stop` | Show whether the host runs / stop it. |
| `clipmcp autostart on\|off\|status` | Start the host at login (XDG autostart, Windows Run key, macOS LaunchAgent). |
| `clipmcp serve` | The MCP server for agents (stdio). |

## Tray icon

While the host runs, an icon in the system tray (menu bar on macOS) gives quick access:
**Open history in browser** (also a left click on Linux and Windows), the most recent entries
(click to copy one again), **Start at login** and **Quit** (stops the host, and with it the
clipboard function).

<img src="docs/screenshots/tray-menu.png" alt="Tray menu: open history, the recent entries, start at login, quit" height="260">&nbsp;&nbsp;
<img src="docs/screenshots/tray-tooltip.png" alt="Tray tooltip: clipmcp, clipboard history for AI agents" height="105">

On GNOME the tray needs the *AppIndicator and KStatusNotifierItem Support* extension; without
a tray the host simply runs without icon. `CLIPMCP_NO_TRAY=1` turns the icon off.

## History UI

Search, filter by agent, session, kind or pinned state, look at text, rendered HTML and images,
and **copy any entry back to the clipboard** (button, double-click or <kbd>Enter</kbd>).
Pin entries to keep them forever; delete what you do not need. New copies show up live.

**Delete all** and **Delete unpinned** clear the whole history (filters are ignored).
**Settings** edits the configuration below; the page and the tray menu are available in
English and German.

Shortcuts: <kbd>/</kbd> search · <kbd>↑</kbd>/<kbd>↓</kbd> select · <kbd>Enter</kbd> copy ·
<kbd>P</kbd> pin · <kbd>Del</kbd> delete.

Without a configured port the UI uses 47821, or any free port if that one is taken; `clipmcp ui`
and `clipmcp status` always know the current address. A configured port (`--port`,
`CLIPMCP_UI_PORT`, `uiPort`) is used strictly, so a bookmark stays valid.

The UI binds to `::1` (if IPv6 is available) and `127.0.0.1` only, and rejects requests from
other websites. Agents reach the host only through a Unix socket in the private data directory.

## Configuration

Use **Settings** in the history UI, or edit `config.json` in the data directory:

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/screenshots/settings-dark.png">
  <img src="docs/screenshots/settings-light.png" alt="The settings dialog: history size, size limit, port, language, start at login" width="560">
</picture>

```jsonc
{
  "maxEntries": 500,          // unpinned entries kept; older ones are removed
  "maxEntryBytes": 10485760,  // size limit per entry (10 MiB)
  "uiPort": 47821,            // fixed UI port; omit it to let the host pick one (see below)
  "language": "de",           // "en" or "de"; omit it to follow the browser / system
  "emptySessionDays": 30,     // forget a session (and its name) this many days after its last
                              // entry was deleted; 0 = right away, -1 = never
  "notifications": true       // desktop notification when an agent copies (Linux, Windows)
}
```

Changes from the settings page apply immediately, except a new port (restart the host).
Environment variables override the file and cannot be changed in the UI: `CLIPMCP_MAX_ENTRIES`,
`CLIPMCP_MAX_ENTRY_BYTES`, `CLIPMCP_UI_PORT`, `CLIPMCP_LANGUAGE`, `CLIPMCP_EMPTY_SESSION_DAYS`, `CLIPMCP_NOTIFICATIONS`, and `CLIPMCP_DATA_DIR` for
the data directory itself.

| OS | Data directory |
|---|---|
| Linux | `$XDG_DATA_HOME/clipmcp` or `~/.local/share/clipmcp` |
| macOS | `~/Library/Application Support/clipmcp` |
| Windows | `%LOCALAPPDATA%\clipmcp` |

## Platform details

| | Text | HTML | Image |
|---|---|---|---|
| Windows | `CF_UNICODETEXT` | `HTML Format` + text fallback | `PNG` + `CF_DIB` |
| macOS | `public.utf8-plain-text` | `public.html` + text fallback | `public.png` |
| Linux (Wayland) | `text/plain` (+ `UTF8_STRING` …) | `text/html` + text fallback | `image/png` |

Images must be PNG.

## Build from source

Requires the .NET 11 SDK (and clang for Native AOT on Linux).

```sh
dotnet build clipmcp.slnx
dotnet test --solution clipmcp.slnx
dotnet publish src/ClipMcp -c Release -r linux-x64 -o publish   # or win-x64, osx-arm64, …
```

Native AOT has to be built on the target operating system.

## Roadmap

- GNOME without wl-copy
- Signed and notarized macOS binaries

## License

[MIT](LICENSE)
