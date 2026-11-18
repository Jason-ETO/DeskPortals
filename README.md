<div align="center">

  <img src="https://github.com/user-attachments/assets/ccce4afb-fb27-441e-be2a-4e8873b2c284"  height="70"/>

# deskportals
  
</div>

<p align="center">
   <i align="center">A highly customizable, open-source tool for desktop organization.<br><b>Fast, lightweight, and always at hand.</b></i>
</p>

deskportals is a fork of [DeskFrame](https://github.com/PinchToDebug/DeskFrame) by [PinchToDebug](https://github.com/PinchToDebug). Plans and decisions: [docs/DECISIONS.md](docs/DECISIONS.md).

## ✨ Features

- Instant search *(just type when the cursor is over the frame)*
- Fully customizable colors
- Background colors with transparency
- Shows hidden files and file extensions
- Sticky + lockable frames
- Open/close frame toggle
- Lightweight and fast (~75MB RAM usage)
- Sorting options (by name, date, type, etc.)
- Regex search and item filtering
- Option to display per virtual desktop
- Double click on desktop to hide frames
- Grayscale
- Supported languages: English, Spanish, Italian, Mandarin, Polish, Korean
  
...and more!

## 🖼️ Screenshot

<div align="center">
  <table style="border: none; border-collapse: collapse;">
    <tr>
      <td><img src="https://github.com/user-attachments/assets/a220626a-3024-4ee4-9092-3a9fee839f06" height="250"/></td>
      <td><img src="https://github.com/user-attachments/assets/74c361bc-c813-474f-9b23-c67d75a08770" height="250"/></td>
      <td><img src="https://github.com/user-attachments/assets/8c53d585-0b41-4fa9-8ff0-51a414942e7b" height="250"/></td>
      <td><img src="https://github.com/user-attachments/assets/78d2f733-95ad-4642-882b-74c8578b6459" height="250"/></td>
      <td><img src="https://github.com/user-attachments/assets/af708ded-8959-4599-9f67-d1d7258976f6" height="250"/></td>
    </tr>
  </table>
</div>

## 🚀 Quick Start

1. Download `deskportals.exe` and `deskportals-cli.exe` from the [`latest` prerelease](https://github.com/Jason-ETO/deskportals/releases/tag/latest), which CI replaces on each green build of `master`. Or, from a clone of this repository, run `powershell -ExecutionPolicy Bypass -File tools\get-latest.ps1`: it uses Git's stored GitHub login, copies the build into `%LOCALAPPDATA%\Programs\deskportals` (`-Dest` for another folder) and restarts deskportals if it was running from there.
2. Run `deskportals.exe`. Do not run it as administrator (this breaks drag-drop from Explorer).
3. Drag a folder into the frame.

To test a branch before CI publishes it, build it locally with the .NET 8 SDK (no Visual Studio needed): `powershell -ExecutionPolicy Bypass -File tools\build-local.ps1`. The script's header shows how to install the SDK.

## 🛠️ Control

- Settings are stored in `%APPDATA%\deskportals\config.json`.
- `%APPDATA%\deskportals\state.json` shows the live frames, monitors and recent errors.
- `deskportals-cli.exe` (in the same download) reads and controls the running app:

```
deskportals-cli state [--json]
deskportals-cli frame move <frame> <x> <y> [--monitor primary|<index>|<id>]
deskportals-cli frame resize <frame> <width> <height>
deskportals-cli frame lock|unlock|minimize|restore <frame>
deskportals-cli reload
```

`<frame>` is a frame id or name. Commands that change frames need "Allow control commands" in Settings. A move in desktop coordinates that would put the frame's centre off every monitor is refused.

Each frame remembers its monitor (by EDID fingerprint) and its position on that monitor. If the monitor is unplugged, the frame is shown on the primary monitor and goes back when the monitor returns. To move a frame to another monitor, right-click its title bar and pick one under "Preferred screen". Each frame also remembers its position and size per display setup (which screens are connected, at which resolution and scaling) and goes back to them when that setup returns.

## 📊 Claude usage meter

A meter frame shows the Claude plan limits on the desktop: the 5-hour and the weekly limit, each with the used percent and the reset time, and the time of the last update ("as of"). Add one with "Add usage meter" in the tray menu; it moves, locks and parks like other frames (kind `meter` in `deskportals-cli state`). It shows "no data" until the file below exists, and greys out a limit whose reset time has passed.

The values come from Claude Code: `tools\claude-statusline.ps1` is a Claude Code [status line](https://code.claude.com/docs/en/statusline) script. Claude Code runs it after each reply; it writes `%APPDATA%\deskportals\claude-usage.json` and prints a short status line such as `5h 42% | wk 18%`. To set it up, add this to `%USERPROFILE%\.claude\settings.json` (with forward slashes in the path to the clone of this repository):

```json
{
  "statusLine": {
    "type": "command",
    "command": "powershell -NoProfile -ExecutionPolicy Bypass -File C:/path/to/deskportals/tools/claude-statusline.ps1"
  }
}
```

Limits are reported only for Pro and Max plans, after the first reply of a session. The meter is only as fresh as the last reply of a Claude Code session on this PC; cloud sessions count against the same limits but do not update the file.

## ⌨️ Tips

- Type while focused to search.
- Scroll content with the mouse wheel.
- Right-click the title bar for options and customization.
- Settings > Options > Theme switches the dialogs and menus between light, dark and following Windows.

## 📝 Important

The project is under development and may contain bugs.

## 📜 License

This project is licensed under the MIT License. See [LICENSE.txt](LICENSE.txt).

## 🌟 Credits

- [DeskFrame](https://github.com/PinchToDebug/DeskFrame) by PinchToDebug - [MIT License](LICENSE.txt) ([support the original author on Ko-fi](https://ko-fi.com/J3J61PAH6H))
- [WPF UI](https://github.com/lepoco/wpfui) - [MIT License](https://github.com/lepoco/wpfui/blob/main/LICENSE)
- [SVG.NET](https://github.com/svg-net/SVG) - [MS-PL License](https://github.com/svg-net/SVG?tab=MS-PL-1-ov-file#readme)
- [VirtualDesktop](https://github.com/Slion/VirtualDesktop) - [MIT License](https://github.com/Slion/VirtualDesktop/blob/main/LICENSE)
- [H.Hooks](https://github.com/HavenDV/H.Hooks) - [MIT License](https://github.com/HavenDV/H.Hooks?tab=MIT-1-ov-file#readme)
- [Microsoft.WindowsAPICodePack.Shell](https://github.com/contre/Windows-API-Code-Pack-1.1) - [Custom License](https://github.com/contre/Windows-API-Code-Pack-1.1?tab=License-1-ov-file)
