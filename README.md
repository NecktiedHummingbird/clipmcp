# clipmcp

**Clipboard for AI agents, with history.** An [MCP](https://modelcontextprotocol.io) server that lets
agents such as Claude Code put text, rich text (HTML) and images on your system clipboard,
plus a lightweight browser UI to search the history and copy any entry again.

- **Cross-platform:** Linux (Wayland), Windows, macOS
- **Lightweight:** one Native AOT binary (~20 MB) plus the SQLite library, no runtime needed;
  the UI is a single HTML page in your browser
- **History with context:** title, content, time, agent and session of every copy
- **Local only:** data stays in a SQLite file on your machine; the UI listens on loopback only

## Install

Download the archive for your platform from the
[releases](../../releases), unpack it and put the folder somewhere permanent
(e.g. `~/.local/opt/clipmcp`). Keep `clipmcp` and the `*sqlite3*` library together.

**Linux:** clipmcp uses `wl-copy` from [wl-clipboard](https://github.com/bugaevc/wl-clipboard)
(`pacman -S wl-clipboard`, `apt install wl-clipboard`, `dnf install wl-clipboard`).
Only Wayland sessions are supported.

**macOS:** the binaries are not notarized yet. After unpacking, remove the quarantine flag:
`xattr -d com.apple.quarantine clipmcp libe_sqlite3.dylib`.

## Use with an agent

Register `clipmcp serve` as an MCP server (stdio). For Claude Code:

```sh
claude mcp add --scope user clipmcp -- /path/to/clipmcp serve
```

Other MCP clients use the usual JSON configuration:

```json
{
  "mcpServers": {
    "clipmcp": { "command": "/path/to/clipmcp", "args": ["serve"] }
  }
}
```

Then just ask: *"Copy the command to my clipboard"*, *"Put that table on the clipboard as HTML
so I can paste it into an e-mail"*, *"Copy the screenshot.png"*.

### Tools

| Tool | What it does |
|---|---|
| `copy_to_clipboard` | Copies `text`, `html` (optionally with `text` as plain-text fallback) or a PNG image (`imagePath` or `imageBase64`), with an optional `title`. |
| `list_history` | Lists recent entries; search with `query`, filter with `currentSessionOnly`, `agent`, `pinnedOnly`. |
| `restore_from_history` | Puts an entry (by `id`) on the clipboard again. |

Agent and session are detected automatically (the MCP client name; Claude Code's session id or
one id per server process) and can be overridden per call.

## History UI

```sh
clipmcp ui              # starts the UI and opens it in the browser
clipmcp ui --no-browser --port 47821
```

Search, filter by agent, session, kind or pinned state, look at text, rendered HTML and images,
and **copy any entry back to the clipboard** (button, double-click or <kbd>Enter</kbd>).
Pin entries to keep them forever; delete what you do not need. New copies show up live.

Shortcuts: <kbd>/</kbd> search · <kbd>↑</kbd>/<kbd>↓</kbd> select · <kbd>Enter</kbd> copy ·
<kbd>P</kbd> pin · <kbd>Del</kbd> delete.

The UI binds to `::1` (if IPv6 is available) and `127.0.0.1` only, and rejects requests from
other websites. Starting it a second time just opens the browser.

## Configuration

Optional `config.json` in the data directory:

```jsonc
{
  "maxEntries": 500,          // unpinned entries kept; older ones are removed
  "maxEntryBytes": 10485760,  // size limit per entry (10 MiB)
  "uiPort": 47821
}
```

Environment variables override the file: `CLIPMCP_MAX_ENTRIES`, `CLIPMCP_MAX_ENTRY_BYTES`,
`CLIPMCP_UI_PORT`, and `CLIPMCP_DATA_DIR` for the data directory itself.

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
| Linux (Wayland) | `text/plain` | `text/html` only (no fallback yet) | `image/png` |

Images must be PNG.

## Build from source

Requires the .NET 10 SDK (and clang for Native AOT on Linux).

```sh
dotnet build clipmcp.slnx
dotnet test --solution clipmcp.slnx
dotnet publish src/ClipMcp -c Release -r linux-x64 -o publish   # or win-x64, osx-arm64, …
```

Native AOT has to be built on the target operating system.

## Roadmap

- Tray / menu bar icon (open history, recent entries, autostart, quit)
- HTML with plain-text fallback on Wayland
- Signed and notarized macOS binaries

## License

[MIT](LICENSE)
