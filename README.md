# deskportals

DeskPortals puts frames on the Windows desktop. Each frame shows a folder or a web page. It is a fork of [DeskFrame](https://github.com/PinchToDebug/DeskFrame) by PinchToDebug. Plans and decisions: [docs/DECISIONS.md](docs/DECISIONS.md).

## Features

- Folder frames that act like an Explorer folder window: the same keys, menus, drops and views.
- HTML frames that show a local `.html` or `.hta` file or a web page.
- Frames remember their monitor and their position for each display setup.
- A command-line tool that reads and controls the running app.

## Quick start

1. Download `deskportals.exe` and `deskportals-cli.exe` from the [`latest` prerelease](https://github.com/Jason-ETO/deskportals/releases/tag/latest). CI replaces it after each green build of `master`.
2. Run `deskportals.exe`. Do not run it as administrator: that breaks drag-drop from Explorer.
3. Drag a folder into the frame.

For a web page instead of a folder, pick **Add HTML frame** in the tray menu and enter a file or URL. HTML frames use the Microsoft Edge WebView2 Runtime, which comes with Windows 10 and 11.

## Using frames

- A folder frame works like Explorer: double-click a folder to open it, Backspace or Alt+Up to go back, F2 to rename, Ctrl+Z to undo. Right-click shows Explorer's menu.
- Type while a frame has the keyboard to filter its items.
- Right-click the title bar for the frame's options. Double-click it to open the folder in Explorer.
- Settings > Options > Theme sets the dialogs and menus to light, dark or the Windows setting.

## Settings and control

`config.json` holds the settings and `state.json` shows the live frames, monitors and recent errors. Both are next to `deskportals.exe`, or in `%APPDATA%\deskportals` when that folder is read-only (for example under Program Files).

`deskportals-cli.exe` reads and controls the running app:

```
deskportals-cli state [--json]
deskportals-cli frame move <frame> <x> <y> [--monitor primary|<index>|<id>]
deskportals-cli frame resize <frame> <width> <height>
deskportals-cli frame lock|unlock|minimize|restore <frame>
deskportals-cli reload
```

`<frame>` is a frame id or name. Commands that change frames need "Allow control commands" in Settings.

## Monitors

A frame remembers its monitor. When that monitor is unplugged, the frame moves to the primary monitor and goes back when the monitor returns. To move a frame to another monitor, right-click its title bar and use "Preferred screen".

## Build

- `powershell -ExecutionPolicy Bypass -File tools\get-latest.ps1` copies the `latest` build into `%LOCALAPPDATA%\Programs\deskportals` (`-Dest` for another folder).
- `powershell -ExecutionPolicy Bypass -File tools\build-local.ps1` builds the current branch with the .NET 8 SDK. The script's header shows how to install the SDK.

## License and credits

MIT License, see [LICENSE.txt](LICENSE.txt).

- [DeskFrame](https://github.com/PinchToDebug/DeskFrame) by PinchToDebug - [MIT License](LICENSE.txt)
- [WPF UI](https://github.com/lepoco/wpfui) - [MIT License](https://github.com/lepoco/wpfui/blob/main/LICENSE)
- [SVG.NET](https://github.com/svg-net/SVG) - [MS-PL License](https://github.com/svg-net/SVG?tab=MS-PL-1-ov-file#readme)
- [VirtualDesktop](https://github.com/Slion/VirtualDesktop) - [MIT License](https://github.com/Slion/VirtualDesktop/blob/main/LICENSE)
- [H.Hooks](https://github.com/HavenDV/H.Hooks) - [MIT License](https://github.com/HavenDV/H.Hooks?tab=MIT-1-ov-file#readme)
- [WebView2 SDK](https://www.nuget.org/packages/Microsoft.Web.WebView2) - [Microsoft License](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.2903.40/License)
- [Microsoft.WindowsAPICodePack.Shell](https://github.com/contre/Windows-API-Code-Pack-1.1) - [Custom License](https://github.com/contre/Windows-API-Code-Pack-1.1?tab=License-1-ov-file)
