# DeskPortals

DeskPortals puts folders and web pages in movable, resizable frames on the Windows desktop. It is a private fork of [DeskFrame](https://github.com/PinchToDebug/DeskFrame) by PinchToDebug.

## Install and start

1. Download `deskportals.exe` and `deskportals-cli.exe` from the [latest prerelease](https://github.com/Jason-ETO/deskportals/releases/tag/latest).
2. Run `deskportals.exe` without administrator privileges so you can drag files from Explorer.
3. Drag a folder into the frame, or choose **Add HTML frame** from the system tray menu and enter a file or URL.

From a checkout, you can also install the latest build with `powershell -ExecutionPolicy Bypass -File tools\get-latest.ps1`.

## Features

### Folder frames

Double-click a folder to open it in the frame. Press Alt+Up to go up a level, type to filter items, or press F2 to rename a selection. Right-click an item for its Explorer menu. Double-click the title bar to open the folder in Explorer.

### HTML frames

Open a local `.html` or `.hta` file or an HTTP or HTTPS page. HTML frames require the Microsoft Edge WebView2 Runtime. You can click, scroll and copy text, but you cannot type into a page. Ctrl+click a web link to open it in your default browser.

Right-click the title bar to refresh the page or change its source. Local pages reload when files in their folder change. Only open trusted `.hta` files because they can read local files and run commands.

### Snapping

When you move or resize a frame, its edges snap within 8 pixels of nearby visible frames or a monitor's work area. When resizing, only the edges you drag snap.

### Arrange frames

Open **Settings > Arrange frames** to see all frames across your monitors. Drag a frame to move it, drag its bottom-right corner to resize it, or enter X, Y, width and height in screen pixels. Changes take effect immediately.

Align one frame to its screen's work area. Ctrl+click several frames to align them with each other, space them evenly or match the size of the first frame selected.

![Arrange frames window showing test frames](docs/images/arrange-frames.png)

### Monitors

DeskPortals remembers frame positions and sizes for each display setup. If you disconnect a monitor, its frames move to the primary monitor and return when you reconnect it. Moving a frame by hand while its monitor is disconnected reassigns it. To choose a monitor, right-click the title bar and select **Preferred screen**.

### Command line

Use `deskportals-cli.exe` while DeskPortals is running. Run `state` to list frames, monitors and recent errors. For commands that change frames, enable **Allow control commands** in Settings.

```text
deskportals-cli state [--json]
deskportals-cli frame move <frame> <x> <y> [--monitor primary|<index>|<id>]
deskportals-cli frame resize <frame> <width> <height>
deskportals-cli frame lock|unlock|minimize|restore <frame>
deskportals-cli reload
deskportals-cli quit
```

Use a frame ID or unique name for `<frame>`. Positions and sizes use device-independent pixels. With `--monitor`, coordinates are relative to that monitor's work area.

## Example pages

Choose **Add HTML frame** and browse to a page in [examples/](examples/). Keep companion files beside the page.

- [ai-math-github.html](examples/ai-math-github.html) - Recent AI maths papers, projects and Lean repositories, read from GitHub. Keep [ai-math-github.config.js](examples/ai-math-github.config.js) alongside it to configure sources.
- [aud-cny.html](examples/aud-cny.html) - Hourly AUD to CNY exchange rates from Yahoo Finance.
- [calendar-today.hta](examples/calendar-today.hta) - Events of the next 7 days from a Google Calendar, in this PC's time zone. Save your private Google Calendar iCal URL on one line in `calendar-today.secret.txt`.
- [claude-usage.hta](examples/claude-usage.hta) - Local Claude Code token use and weekly limit. Keep `claude-usage.ps1` beside it and sign in to Claude Code.
- [codex-usage.hta](examples/codex-usage.hta) - Local Codex token use and plan limits. Keep `codex-usage.ps1` beside it and sign in to the Codex CLI.
- [frame-template.html](examples/frame-template.html) - Copy this starter page and replace the sample content.
- [weather.html](examples/weather.html) - Melbourne weather from Open-Meteo. No API key required.

## Build from source

On Windows, install the .NET 8 SDK and run this command from the repository root.

```powershell
powershell -ExecutionPolicy Bypass -File tools\build-local.ps1
```

Quit any running copy, then start `artifacts\local\deskportals.exe`. The script builds the desktop app only.

See [docs/DECISIONS.md](docs/DECISIONS.md) for design and build decisions.

## License and credits

MIT License, see [LICENSE.txt](LICENSE.txt).

- [DeskFrame](https://github.com/PinchToDebug/DeskFrame) by PinchToDebug - [MIT License](LICENSE.txt)
- [WPF UI](https://github.com/lepoco/wpfui) - [MIT License](https://github.com/lepoco/wpfui/blob/main/LICENSE)
- [SVG.NET](https://github.com/svg-net/SVG) - [MS-PL License](https://github.com/svg-net/SVG?tab=MS-PL-1-ov-file#readme)
- [WebView2 SDK](https://www.nuget.org/packages/Microsoft.Web.WebView2) - [Microsoft License](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.2903.40/License)
- [Microsoft.WindowsAPICodePack.Shell](https://github.com/contre/Windows-API-Code-Pack-1.1) - [Custom License](https://github.com/contre/Windows-API-Code-Pack-1.1?tab=License-1-ov-file)
