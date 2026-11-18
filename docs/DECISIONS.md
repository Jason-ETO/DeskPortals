# deskportals - decisions

Agreed with Jason (GitHub: Jason-ETO) on 2026-11-04. These replace the original handoff brief where they differ. Do not re-open them unless asked.

## Goal

deskportals is a private fork of DeskFrame (https://github.com/PinchToDebug/DeskFrame, MIT, C# WPF .NET 8). It adds:

1. JSON config instead of the registry
2. Control API (state file + named pipe + CLI)
3. Monitor fingerprint + parking

## Identity

- deskportals fully replaces DeskFrame on Jason's PC. They do not run side by side.
- Full rename from DeskFrame to deskportals: exe/assembly, process check, namespaces, class names, `.sln`/`.csproj`, UI text in all languages, tray, Run-key value, `%APPDATA%` folder.
- Exceptions: LICENSE.txt and the DeskFrame credit in README stay (MIT requirement); the registry import reads `HKCU\SOFTWARE\DeskFrame`.
- No upstream merges. The `upstream` remote is for reference only.
- Remove the built-in updater (`Updater.cs`, tray "Check for updates", AutoUpdate toggle).
- Remove the Settings "Export settings" button.
- Version starts at 0.1.0.
- Autostart via the registry Run key (value `deskportals`), on by default.
- Never run elevated (breaks drag-drop from Explorer). Keep settings out of the app folder.

## Config

- Typed model (app settings, frame settings, global defaults) in a separate `net8.0` class library with xUnit tests. No Windows APIs in the library, so tests run on Linux too.
- One file: `%APPDATA%\deskportals\config.json`, with a schema version, debounced atomic writes.
- Each frame has a stable GUID. A frame name is an alias only.
- File-frame (shortcuts only) folders live in `%APPDATA%\deskportals\shortcuts\<guid>`.

### One-time import from DeskFrame

- Runs only when `config.json` is missing and `HKCU\SOFTWARE\DeskFrame` exists.
- Assigns a GUID to each imported frame.
- Moves `%APPDATA%\DeskFrame\<guid>` folders to `%APPDATA%\deskportals\shortcuts\<guid>` and rewrites the frame paths.
- Deletes `HKCU\SOFTWARE\DeskFrame` only after `config.json` is written and read back successfully.
- Rollback to DeskFrame needs a manual `.reg` export made before the first run.

## Control API

- `%APPDATA%\deskportals\state.json`: frames (id, name, folder, monitor, position, size, locked/minimized), monitors, the last 50 errors (in memory only, no log file). Atomic, debounced writes on change.
- Reason: Claude's device shell on Jason's PC is a Linux VM. It can read files in a connected folder but cannot reach Windows named pipes.
- Named pipe `\\.\pipe\deskportals`.
- CLI is a separate console exe, `deskportals-cli.exe`.
- The CLI accepts a frame GUID or a frame name. If a name matches more than one frame, it refuses and lists the matching GUIDs.
- Read commands are always on.
- Write commands (move, resize, lock/unlock, minimize/restore, reload) need a Settings toggle backed by a config key, off by default. No add/remove frame.

## Monitors

- Monitor identity: EDID-based ID from `QueryDisplayConfig` (manufacturer, product, connector). Resolution and position are tie-breakers only. GDI names such as `\\.\DISPLAY2` are not used for identity, because they can renumber.
- Each frame stores its monitor ID and its position relative to that monitor's work area, in that monitor's DIPs.
- Monitor missing: show the frame at the same relative position in the primary monitor's work area, clamped to fit. Keep the original assignment and restore it when the monitor returns.
- If the user moves a parked frame by hand, the frame is reassigned to the monitor it is now on.
- Handle hot-plug and per-monitor DPI.

## Workflow

- Branch names: see `CLAUDE.md`.
- Claude merges a branch into `master` when CI is green.
- CI: one GitHub Actions job on `windows-latest`. It builds Release and runs the unit tests. Full MSBuild is needed because of the COM references.
- Distribution: each green `master` build replaces the exe files on one `latest` prerelease (see "Decisions after the artifact quota"). Unsigned builds. No auto-update.

## Decisions after step 2

- Compiler warnings (mostly nullable, from upstream): fix only in code we touch. No project-wide cleanup, no suppression.
- The one-time import also removes the old `DeskFrame` value from the HKCU Run key, so DeskFrame no longer starts at login.
- Exe size (about 82 MB zipped): leave as is; no single-file compression.
- Upstream GitHub issue templates removed.
- Planned without a decision: named mutex for single instance (step 3); "Reset default style" rewritten on the typed config, fixing the upstream bug that also deleted DoubleClickToHide (step 3); move DPI settings out of `app.manifest` (WFAC010) with the per-monitor DPI work (step 5).

## Decisions after step 3

- `deskportals-cli` prints readable text by default; `--json` prints JSON (`state --json` prints the same document as state.json).
- All errors go to state.json. Import and config.json failures also show a message box at startup, so missing frames are never silent.
- Until step 5, `frame move` uses desktop coordinates in DIPs; step 5 adds a `--monitor` option.
- Planned without a decision: the CLI is NativeAOT and ships in the same artifact; the pipe accepts only the current Windows user.

## Decisions after step 4

- A frame belongs to the monitor under its centre.
- When the saved offset is off the work area (resolution or scaling changed), the frame is shown clamped inside the work area and the saved offset is kept, so it returns to its spot when the resolution comes back.
- `deskportals-cli frame move ... --monitor <m>`: m is `primary`, a 1-based index in the order of `state` (primary first, then left to right), or a monitor id.
- Claude reads state.json by Jason connecting `%APPDATA%\deskportals` as a folder; no mirror copy.
- Matching (planned without a decision): same id first; a monitor of the same make and product on another connector only matches at the stored desktop position (a cable moved to another port). This keeps frames of one of two identical monitors from jumping to the other when it is unplugged; they are parked instead.

## Decisions after step 5

- CI runs a smoke test on the Windows runner (`ci/smoke-test.ps1`): seeds DeskFrame registry settings, starts the published app three times and checks the import, config.json, state.json and deskportals-cli. Monitor unplugging is not covered (one virtual screen).
- The "Allow control commands" text stays English in all languages (English fallback); no machine translations.

## Decisions after the first test on Jason's PC

- `deskportals-cli frame move <frame> <x> <y>` (desktop coordinates) refuses a position that puts the frame's centre off every monitor (exit 1, nothing moves). With `--monitor`, the offset is kept and the frame is shown clamped, as before.
- Saved position: explicit actions save the new spot (a move by hand, a CLI move and a CLI resize, including when the frame is shown clamped). Only automatic placement keeps the old offset: clamping into the work area and parking. A parked frame keeps its assignment after a CLI resize.
- Preferred screen: a frame's preferred screen is its home monitor (the existing assignment). The title-bar right-click menu has a "Preferred screen" submenu listing the screens in `state` order with the current one marked; an unplugged preferred screen shows as disconnected. Picking a screen moves the frame there at the same offset, clamped to fit. Dragging to another screen still changes it. The menu text is English in all languages.
- Location profiles: each frame keeps a profile (monitor, offset, width, height) per display setup. A setup is the set of connected screens (EDID ids) with each one's resolution and scaling. When the setup changes without the user moving the frame, its last position and size are saved for the old setup and its saved profile for the new setup is restored. A setup seen for the first time uses the rules above (home screen at its offset, parked or clamped). A move by hand, a CLI move or resize, or a Preferred screen pick changes only the current setup, so a parked frame moved by hand still returns to its screen when the old setup comes back. The last setup is stored in config.json, so a change while the app is closed is handled at the next start.

## UI review (2026-11-16)

- Removed: the tray menu's version item and Visit github; the frame's loading ring, hidden-files icon and file-extension icon; the last accessed row and its Frame Settings checkbox; Reload, Hidden files and File extensions in the frame menu; the Settings window footer (Ko-fi, DragWin and Everything Quick Search tiles, "Made with").
- Every frame always shows hidden files and file extensions, with no setting. The stored values stay in config.json but are ignored.
- The About window shows one licence line, "Based on DeskFrame. Copyright (c) 2025 PinchToDebug. MIT License.", with no link, because the download ships no LICENSE file.

## Animation lag (2026-11-18)

- File names have no shadow: the two blurred copies behind each name (one blur effect each, re-rendered every animation frame) are removed, and so is Frame Settings' "Text shadow color". The stored value stays in config.json but is ignored.
- The grayscale shader is attached to the file area only while it has an effect (grayscale on, and strength above 0).
- Minimize and expand are instant: animating the height of a transparent window lags. "Animation speed" still sets the hover fade.
- The hover fade (opacity and colours) stays animated; if it still lags after testing, it becomes instant too.

## Frame behaviour and system look (2026-11-18)

- Change folder (and Pick folder for a missing folder) always resets the title to the new folder's name, even a custom title.
- Double-clicking a folder always opens it inside the frame, in grid and details view. The "Open folder inside window" setting is removed; the stored value is ignored.
- The title-bar right-click menu becomes a native Windows menu (Win32), like Explorer's. Toggles become check marks.
- File items look like Windows desktop icons: same font, size, selection box and text shadow.
- Settings and Frame Settings become standard Windows 10 dialogs (plain WPF controls, system theme), replacing the WPF UI Fluent look.
- Shortcuts removed: the Settings Shortcuts box, Alt while moving a frame (stick with a gap), Alt + drag (reorder items), Ctrl + scroll (icon size), F2 (rename) and scroll on the title bar (bring forward / send back). Ctrl-click and Shift-click selection, typing to search and renaming from the menu stay. Existing custom item orders can still be switched on or off and deleted.
- Views like File Explorer's: Icons, List and Details, chosen from View in the title-bar menu (config: ShowInGrid for the icon views, ShowAsList for List). List shows a 16 px icon and the name in columns filled top to bottom and scrolls sideways. Details has Explorer-style rows and headers. Hover and selection use Explorer's dark-mode greys (#4D4D4D, #777777) in the dark theme and a see-through version of its light blue in the light theme, so white names stay readable on the wallpaper; this replaces the desktop-icon colours.
- Right-clicking a frame's empty space shows Explorer's menu for the folder's empty space (the folder view object's IContextMenu: New, Properties, Open in Terminal and other extensions), with the frame's View, Sort by and Refresh on top like Explorer's. The title-bar menu stays the frame's own menu.
- The title shows the folder the frame is showing: a subfolder's name after opening it, and the frame's folder name again after Back; it follows renames. At the frame's own folder a custom title (Frame Settings) still wins, and file frames keep their name.
- Frame Settings has no Revert button; changes apply live and Close keeps them.
- Theme: Settings > Options has Theme (Follow system, Light, Dark), default Follow system (Windows' app mode). It covers Settings, Frame Settings, About, the colour picker, the frame's native menu (and so the file menu) and the tray menu. Frames are not themed. Dark dialogs use own Windows 10 style dark templates (DarkLook.xaml); native menus use the undocumented uxtheme dark mode (Windows 10 1903+).

## Order of work

| # | Branch | Work | Verify |
|---|---|---|---|
| 1 | `ci/windows-build` | Windows CI | CI green on `master` |
| 2 | `feature/rename-deskportals` | Full rename; remove updater and Export button | Exe is `deskportals.exe`, no update UI, otherwise behaves like DeskFrame v1.44.0 (still on the registry) |
| 3 | `feature/json-config` | Typed config + one-time import | Unit tests pass; Jason's frames survive; registry key gone; file frames still open |
| 4 | `feature/control-api` | state.json + pipe + CLI | state.json updates when a frame moves; CLI returns the same data |
| 5 | `feature/monitor-parking` | Monitor fingerprint + parking | Matching unit tests pass; unplug/replug a monitor and check state.json |

## Coding preferences

- ASCII hyphen-minus only in all output and files; no en/em dashes.
- Minimal, surgical changes; match existing style; no speculative features or abstractions.
- State assumptions; ask when unclear; define verifiable success criteria per step.

## Decisions after the artifact quota (2026-11-17)

- Cause: GitHub counts artifact storage in GB-hours over the billing month (Free: 500 MB on average). About 5 GB kept for about 12 days used it up; deleting artifacts does not give it back before the cycle resets.
- Builds are no longer CI artifacts. Each green `master` build replaces the exe files on the `latest` prerelease (release files do not use Actions storage); `tools/get-latest.ps1` downloads from it. PR runs upload nothing; the UI checks (`ci/ui-check.ps1`) test PR builds on the runner instead of a test on Jason's PC.
- Smoke-test data is uploaded only when a run fails (3 days).

## Claude usage meter (2026-11-17)

- A new frame kind shows Claude plan usage on the desktop: two bars (5-hour and weekly limit) with the used percent, the reset time and the time of the last update.
- Data source: the only documented one is the Claude Code status line input (`rate_limits.five_hour` and `rate_limits.seven_day`, each with `used_percentage` and `resets_at`; Pro/Max only, present after the first API response of a session). A status line script on Jason's PC writes them to `%APPDATA%\deskportals\claude-usage.json`; the meter frame reads that file.
- Values are only as fresh as the last turn of a Claude Code session on the PC. Cloud sessions use the same limits but cannot update the file.
- Planned without a decision: the script lives in `tools/` and the Local session sets it up; atomic writes; the frame shows "no data" when the file is missing and greys out a window whose reset time has passed; the meter frame moves, locks and parks like other frames and appears in state.json and the CLI as a frame of kind `meter`.
- Adding a meter (Jason, 2026-11-17): tray menu item "Add usage meter" (English in all languages); any number of meter frames; removed with the frame menu's Remove like other frames.
- Planned without a decision: a meter's title-bar menu has only Lock, Preferred screen and Remove (no folder items, no Frame Settings). The file stores times as Unix seconds (`fiveHour`, `sevenDay`: `usedPercentage`, `resetsAt`; `updatedAt`); the meter shows times on a 24-hour clock in English ("resets 14:30", "Tue 09:00" for other days). A bar turns red from 90%. CI checks the script and the meter in its own `ci/meter-check.ps1` (UI Automation, after `ci/ui-check.ps1`), which adds a meter frame to config.json and restores the file afterwards.
