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
- Never run elevated (breaks drag-drop from Explorer). Settings live next to the exe (see "App data next to the exe", which replaces "keep settings out of the app folder").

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
- Claude reads state.json by Jason connecting the data folder (next to deskportals.exe since 2026-11-23) as a folder; no mirror copy.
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

## Frames act like Explorer folder windows (2026-11-19)

Goal: everything you do with files in a frame works as in a File Explorer folder window.

- Focus: clicking a frame gives it the keyboard until you click elsewhere; it still stays at desktop level, behind windows. Hovering no longer takes the keyboard. The selection stays when the mouse leaves or another window gets focus, like Explorer.
- Keys: Delete, Shift+Delete, Ctrl+C, Ctrl+X, Ctrl+V, Ctrl+A, Ctrl+Z, Enter, Backspace and Alt+Left (Back), Alt+Up, arrows, Home, End, F2, F5, Alt+Enter, Shift+F10 and the menu key, Ctrl+Shift+N. File operations go through the shell, so they behave as in Explorer (Recycle Bin, confirmations, conflict dialogs).
- Ctrl+Z: Explorer's undo history is inside Explorer and not reachable from another process, so frames keep their own undo for what they do: rename, new folder, paste, and (with the drop rules) drops. Delete is not undone (restore from the Recycle Bin): undoing a recycle has no public API.
- F2 and Ctrl+scroll come back (this reverses part of 2026-11-18). Ctrl+scroll steps through the views like Explorer: Details, List, then the icon sizes.
- Typing still opens the frame's filter box (Explorer has type-to-select instead). Backspace edits the filter while it has text, otherwise it goes Back.
- Back and Alt+Up never go above the frame's own folder.
- Dragging on empty space in the file area draws a selection box; the frame moves only by its title bar.
- Right-click and drag-out act on the whole selection.
- Drops use Explorer's rules: same drive moves, another drive copies, Ctrl copies, Shift moves, right-drag shows the Copy/Move/Create shortcut menu, with the conflict dialog and undo. File frames still make shortcuts for drops and pastes.
- Shipped as three PRs: focus and keys; selection box and multi-item menu and drag; drop rules.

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

## Claude usage meter (2026-11-17, removed 2026-11-18)

- Built in #46 (a frame kind `meter` fed by a Claude Code status line script) and removed by Jason on 2026-11-18: too difficult to keep fed.
- Why: the Claude desktop app does not run status lines, so only CLI sessions updated the meter. No other source works unattended: the desktop app's usage card is not readable by scripts, `~/.claude.json` (`cachedUsageUtilization`) refreshes only in interactive CLI sessions, and polling the unofficial usage endpoint with the CLI login stops ~8 h after the CLI last ran unless deskportals renews the token itself.
- If it comes back: start from the revert of #46 (code, `ci/meter-check.ps1`, `tools/claude-statusline.ps1`).

## App data next to the exe (2026-11-23)

- All app data lives in the folder of deskportals.exe: config.json and its backups, state.json, the file-frame `shortcuts\<guid>` folders and (with the folder-load work) the icon cache. This replaces the `%APPDATA%\deskportals` paths above.
- When the exe's folder is read-only (for example Program Files), the app falls back to `%APPDATA%\deskportals`.
- First start: if the exe's folder has no config.json and `%APPDATA%\deskportals` has one, everything is copied over, file-frame paths are rewritten, config.json is written last and read back, and only then is `%APPDATA%\deskportals` deleted. If the move fails, the app uses `%APPDATA%\deskportals` for that session and tries again at the next start.
- Side effects: a test build in another folder keeps its own settings (unless `%APPDATA%\deskportals` still exists, which it then takes over), and Claude sessions on Jason's PC, which see a redirected copy of `%APPDATA%`, can read the real config.json and state.json.

## Folder loading (2026-11-23)

- Cause of the slow, top-to-bottom loading: each item waited for its icon, fetched one at a time on the UI thread, before it was added.
- Items show in one batch: names at once, cached icons at once, a generic file or folder icon until the real icon arrives from a worker thread (STA, 2-4 threads).
- Icon cache in memory and in `iconcache.bin` in the data folder: 20 MB, least used dropped, entries of deleted files pruned. A cached icon shows at once and is fetched again once per session at low priority; it is swapped if it changed.
- Files whose icon comes from their type share one icon. Per-file icons: shortcuts, .exe, .ico and similar, types with a thumbnail or icon handler or a `%1` default icon (from the registry), folders with a desktop.ini, and all folders above 32 px (content previews).
- After a folder loads, the icons of its direct subfolders (up to 50 folders, 200 items each) load at low priority.
- File changes are debounced (150 ms) and update only what changed: unchanged items keep their object and icon.
- Folder sizes are worked out in the background and only while Details view is shown; the frame menu's Folder size line appears once it is known.
- state.json: each frame's `lastLoad` (folder, items, `itemsMs`, `iconsMs`).

## Title bar and right-click (2026-11-23)

- Double-clicking a frame's title bar opens the folder it shows (a subfolder after opening one; a file frame's shortcuts folder) in Explorer. Double-click no longer minimizes; the chevron does. Double-clicks on the title bar's own controls (Back, chevron, search box) are ignored.
- The ~1 s delay of a right-click on empty space comes from AMD Software's menu extension (atiacm64.dll, CLSID {5E2121EE-0300-11D4-8D3B-444553540000}): its QueryContextMenu takes ~1 s every time; all other extensions together take under 0.1 s. Not fixed in code: Jason disables it himself if wanted (Shell Extensions Blocked key in HKCU).

## Custom item order removed (2026-11-23)

- Sort by > Custom (Enabled, Delete) is removed: no custom order can be made since Alt + drag went (2026-11-18), and Jason's frames had none saved. Frames no longer apply a saved custom order; `enableCustomItemsOrder` and `customOrderFiles` stay in config.json but are ignored. The unused reorder code (move bar, MoveItemToPosition) is gone too.

## Leftovers removed (2026-11-23)

- Removed code that could no longer run: the last-accessed row (sorting, tracking on open, the resize hook), the hidden-files and file-extension checks (both always on), LoadUrlIconAsync with GetDefaultBrowserPath, ChangeIsBlack, SetCornerRadius, two event handlers with no control, seven unused Win32 imports and EnumWindowCallback.
- Removed the Ko-fi badge (DeskFrame author's link) from Frame Settings, with its image.
- Config keys of removed features are no longer kept: showHiddenFiles, showFileExtension, showFileExtensionIcon, showHiddenFilesIcon, lastAccessedToFirstRow, lastAccessedFiles, enableCustomItemsOrder, customOrderFiles, folderOpenInsideFrame and listViewFontShadowColor are ignored on load and gone after the next save (this replaces "the stored value stays in config.json" in the sections above). The DeskFrame import no longer reads them.

## HTML frames (2026-11-23)

- New frame kind `html` (FrameConfig.Kind; folder frames are `folder`) that shows a local .html file or an http(s) URL (FrameConfig.Source). Added from the tray: "Add HTML frame" asks for the file or URL (text box and Browse).
- Engine: WebView2 (Edge, ships with Windows 10/11). Folder frames are layered see-through windows, in which WebView2 cannot draw, so HTML frames use an opaque window; the page takes clicks and scrolling (no typing, see below). A page with no background colour shows the app theme's background (dark grey or white).
- Same title bar as other frames: move, lock, minimize, parking and location profiles work the same. Title: the custom title if set, else the page's `<title>`, else the file name or host. Back and Alt+Left use the page history. Double-clicking the title bar shows a local file in Explorer and opens a URL in the default browser.
- No typing (Jason, 2026-11-23, after testing): a page cannot get the keyboard while its frame is a child of the desktop window (Explorer's process); every way of moving the focus into the page failed. Making the frame a normal window while in use did work, but it flashed when it left the desktop layer and could not be made flash-free. So HTML frames stay on the desktop layer like folder frames: pages can be clicked, scrolled and read, not typed into. F5 and Alt+Left work on the title bar.
- Links and pop-ups always open in the frame. No default page menu and no DevTools (the page's own right-click handling still works). Ctrl+scroll zooms the page; the zoom is not saved.
- Reload: a local page reloads when a file in its folder changes (its own file, styles, scripts); Refresh in the title-bar menu and F5 reload any page. A minimized frame suspends its page.
- After a restart a frame opens its source, or, with the title-bar menu check "Remember last page" (per frame, off by default), the last page it showed (not the scroll position).
- WebView2 keeps cookies, logins and cache in one `webview2` folder in the data folder, shared by all HTML frames.
- Planned without a decision: the title-bar menu hides folder-only items (Sort by, View, Open folder, the file counts) and adds "Change file or URL...", Refresh and "Remember last page"; Change file or URL resets a custom title, like Change folder. Frame Settings applies only to the title-bar look, and idle opacity does not apply (window opacity needs a layered window). state.json and the CLI show the kind and source; the CLI `reload` (all frames) reloads the pages too. A missing WebView2 Runtime shows a message in the frame and an error in state.json. The new texts are English in all languages. The page keeps a 5 px edge so the frame can still be resized. CI checks HTML frames in `ci/html-check.ps1`.

## Frame size saved after a resize (2026-11-23)

- Resizing a frame by hand did not save its new width: WPF does not update Width and Height of a frame (a child of the desktop window), and WM_SIZING stored that old value, so a restart or Lock put the old width back. The frame now takes its size from the window when a move or resize ends (WM_EXITSIZEMOVE), before the location profile is recorded; a minimized frame keeps its expanded height. ui-check drags the Docs frame's edge and checks the stored width.
