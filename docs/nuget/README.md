# clipmcp

**Clipboard for AI agents, with history.** An [MCP](https://modelcontextprotocol.io) server that lets
agents such as Claude Code put text, rich text (HTML) and images on your system clipboard, plus a
lightweight browser UI to search the history and copy any entry again.

Linux (Wayland), Windows and macOS. This package contains Native AOT builds for linux-x64,
linux-arm64, win-x64 and osx-arm64; `dnx` picks the right one.

## Use with an agent

Needs the .NET SDK 10 or later (for `dnx`). For Claude Code:

```sh
claude mcp add --scope user clipmcp -- dnx NecktiedHummingbird.clipmcp --yes -- serve
```

Other MCP clients:

```json
{
  "mcpServers": {
    "clipmcp": {
      "command": "dnx",
      "args": ["NecktiedHummingbird.clipmcp", "--yes", "--", "serve"]
    }
  }
}
```

The clipboard is owned by a small background process, the host. Agents ask you before starting
it; to start it yourself and let it start at login:

```sh
dnx NecktiedHummingbird.clipmcp --yes -- ui              # starts the host, opens the history
dnx NecktiedHummingbird.clipmcp --yes -- autostart on
```

`dnx` not found? Some Linux SDK packages (e.g. Arch) ship only `dotnet`. Use `dotnet dnx`
instead, in the MCP configuration too: command `dotnet`, arguments starting with `dnx`.

Without a version, `dnx` runs the newest release. To stay on one, use
`NecktiedHummingbird.clipmcp@0.3.0`.

Documentation, screenshots and other ways to install (WinGet, archives):
https://github.com/NecktiedHummingbird/clipmcp
