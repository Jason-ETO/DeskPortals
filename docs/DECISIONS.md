- 2026-12-15: the AI maths page shows one list: maths and Lean big news of the last 7 days from OpenAI, Anthropic, Google and Lean.
- 2026-12-15: the AI maths page also shows OpenAI's maths announcements in openai/math with their new papers.
- 2026-12-15: the AI maths page also shows Anthropic's new formal-math projects, and warns when a source's layout has changed.
- 2026-12-15: the AI maths page uses Material 3 list items and shows less text.
- 2026-12-15: the AI maths page shows the latest item of each source with nothing this week under "Earlier".
- 2026-12-15: the AI maths page uses Fluent 2, light or dark as the system setting.
- 2026-12-15: the AI maths page leaves out repositories that only say "proof" (FlashProve) and sorts Earlier newest first.
- 2026-12-15: the AI maths page shows a one-line About under each headline.
- 2026-12-15: the AI maths page shows source logos and the full About.
# DeskPortals - decisions

Jason's decisions (GitHub: Jason-ETO), first agreed on 2026-11-04. This file describes how DeskPortals works now: one current rule per topic, and a dated changelog at the end. Do not re-open a decision unless Jason asks. When a decision changes, edit its topic in place and add a changelog line; do not append "this replaces X above".

## Lessons for future work (2026-11-23)

Learned from PRs #1 to #59. Rules for every session:

- **Direction:** new features act like File Explorer and native Windows (menus, dialogs, keys, drops, views) unless Jason says otherwise.
- **Feasibility first:** a feature that depends on outside data or an API starts with a short spike that proves the source works unattended; Jason then decides whether to build it. (The usage meter, #46, was built and removed the same day because no source stayed fed.)
- **Measure first:** find the cause of slowness by measuring before changing code (state.json `lastLoad`, timing each shell menu handler). The causes so far were blur effects re-rendered per frame, icons fetched on the UI thread, and a third-party shell extension (AMD), which is not ours to fix.
- **One PR at a time:** branch from `master` after the previous PR merges. Do not stack branches: force-push is blocked, so stacks end in cross-merges.
- **UI checks locally first, only the affected ones (Jason, 2026-12-13):** before pushing a UI change, first work out which checks the change can affect, and test only those locally: the matching sections of `ci/ui-check.ps1` or a small script for the changed behaviour (see `docs/TESTING.md`). Do not run the whole suite each time; CI runs all of it. This keeps CI from becoming the debug loop.
- **Choices made without asking:** allowed for details. List each one in the PR summary; once the PR merges, it is a normal decision here.
- **Removals:** removing a feature also removes its config keys (ignored on load, gone after the next save). Claude proposes removals of upstream DeskFrame features: one audit list, then candidates found in code a task already changes. Jason decides.
- **Environment facts cost the most rediscovery** (artifact storage quota, the MSIX `%APPDATA%` redirect, no `gh` on the PC). Record new ones in `docs/TESTING.md` at once.
- **Texts:** new UI texts are English in all languages (English fallback); no machine translations.

## Goal and identity

- DeskPortals is a private fork of DeskFrame (https://github.com/PinchToDebug/DeskFrame, MIT, C# WPF .NET 8). It started with three additions: JSON config instead of the registry, a control API, and monitor fingerprints with parking. Since then it makes frames behave like Explorer folder windows.
- DeskPortals replaces DeskFrame on Jason's PC; they do not run side by side.
- Full rename from DeskFrame (exe, assembly, namespaces, classes, `.sln`/`.csproj`, UI text, tray, Run-key value, data folder). Exceptions: LICENSE.txt and the DeskFrame credit in README (MIT), and the import, which reads `HKCU\SOFTWARE\DeskFrame`.
- Name: text people read says DeskPortals (README, docs, UI texts, tray, dialogs, CLI and error messages, the exe's product name). File and technical names stay lowercase `deskportals`: the exe and `deskportals-cli`, the data folder, the Run-key value, the pipe and mutex, assembly, project and repository names.
- No upstream merges; the `upstream` remote is for reference only.
- No updater inside the app. Jason's PC gets each new build from the pipeline's install job (see Build, CI and distribution). Version started at 0.1.0.
- Autostart through the HKCU Run key (value `deskportals`), on by default; each start writes it again.
- Never run elevated (breaks drag-drop from Explorer).
- One instance: a named mutex (`Local\deskportals`). A second copy shows "already running" and quits whichever button closes the message.

## App data and config

- All app data lives in the folder of deskportals.exe: config.json and its backups, state.json, the file-frame `shortcuts\<guid>` folders and `iconcache.bin`. When that folder is read-only (for example Program Files), the app uses `%APPDATA%\deskportals`.
- Move from older builds: if the exe's folder has no config.json and `%APPDATA%\deskportals` has one, everything is copied over, file-frame paths are rewritten, config.json is written last and read back, and only then is `%APPDATA%\deskportals` deleted. If the move fails, the app uses `%APPDATA%\deskportals` for that session and tries again at the next start.
- config.json: one file with a schema version, debounced atomic writes. Typed model (app settings, frame settings, global defaults) in the `net8.0` library deskportals.Core, with xUnit tests and no Windows APIs, so the tests run on Linux too.
- Each frame has a stable GUID; the name is an alias only.
- Errors go to state.json. Import and config.json failures also show a message box at startup, so missing frames are never silent.
- Keys of removed features are ignored on load and gone after the next save: showHiddenFiles, showFileExtension, showFileExtensionIcon, showHiddenFilesIcon, lastAccessedToFirstRow, lastAccessedFiles, enableCustomItemsOrder, customOrderFiles, folderOpenInsideFrame, listViewFontShadowColor, doubleClickToHide, autoExpandOnCursor, showOnVirtualDesktops, grayScaleEnabled, grayScaleEnabled_InactiveOnly, maxGrayScaleStrength, snapWidthToIconWidth, snapWidthToIconWidth_PlusScrollbarWidth, hideTitleBarIconsWhenInactive, fileFilterRegex, fileFilterHideRegex.

## One-time import from DeskFrame

- Runs only when config.json is missing and `HKCU\SOFTWARE\DeskFrame` exists.
- Gives each frame a GUID, moves `%APPDATA%\DeskFrame\<guid>` folders to the data folder's `shortcuts\<guid>` (across drives too) and rewrites the frame paths.
- Deletes `HKCU\SOFTWARE\DeskFrame` and the old `DeskFrame` Run value only after config.json is written and read back. Rollback to DeskFrame needs a `.reg` export made before the first run.

## Control API

- state.json (data folder): frames (id, name, title, kind (`folder` or `html`), folder, source (HTML frames), monitor and assigned monitor, offset, position, size, locked, minimized, parked, `lastLoad`), monitors, the last 50 errors (in memory, no log file). Debounced atomic writes on change. Reason: a Claude session may only be able to read files, not reach named pipes.
- Named pipe `\\.\pipe\deskportals`, current Windows user only.
- `deskportals-cli.exe`: a separate NativeAOT console exe in the same download. Readable text by default, `--json` for JSON (`state --json` prints the same document as state.json).
- A frame is named by GUID or name; a name that matches more than one frame is refused with the matching GUIDs.
- Read commands are always on. Write commands (move, resize, lock/unlock, minimize/restore, reload; `reload` also reloads HTML frames' pages) need the Settings toggle "Allow control commands" (config key, off by default). No add/remove frame.
- `frame move <frame> <x> <y>` uses desktop coordinates in DIPs and refuses a position that puts the frame's centre off every monitor (exit 1, nothing moves). `--monitor <m>` (m = `primary`, a 1-based index in `state` order (primary first, then left to right), or a monitor id) keeps the offset and shows the frame clamped.

## Monitors and placement

- Monitor identity: EDID-based id from `QueryDisplayConfig` (manufacturer, product, connector). Resolution and position are tie-breakers only; GDI names such as `\\.\DISPLAY2` are not used. A monitor of the same make and product on another connector matches only at the stored desktop position (a moved cable), so frames of one of two identical monitors are parked rather than jumping to the other.
- A frame belongs to the monitor under its centre (its home or preferred screen) and stores its offset from that monitor's work area, in that monitor's DIPs. Handles hot-plug and per-monitor DPI.
- Home monitor missing: the frame is parked at the same relative position on the primary monitor's work area, clamped, and returns when the monitor comes back. Moving a parked frame by hand reassigns it.
- Offset off the work area (resolution or scaling changed): shown clamped, saved offset kept.
- Explicit actions save the new spot: a move by hand, a CLI move or resize (also when shown clamped), a Preferred screen pick. A resize by hand saves the size too: WPF does not update Width and Height of a frame (a child of the desktop window), so the frame takes its size from the window when the move or resize ends (WM_EXITSIZEMOVE), before the location profile is recorded; a minimized frame keeps its expanded height. Automatic placement (clamping, parking) keeps the old offset. A parked frame keeps its assignment after a CLI resize.
- Preferred screen: the title-bar menu lists the screens in `state` order with the current one marked and unplugged ones as disconnected. A pick moves the frame there at the same offset, clamped.
- Snapping (2026-12-15): while a frame is moved or resized by hand, an edge within 8 px of a target edge jumps onto it, each axis to its nearest target. Targets are the edges of every monitor's work area and of the other visible frames, taken only from rectangles beside the frame (overlapping on the other axis, or within 8 px), so frames snap side by side or stacked and line up with the frame they touch. A resize snaps only the dragged edges. No key turns it off. A move by hand snaps the place the cursor asks for, not Windows' last rect, so a slow drag leaves an edge once it is 8 px away (2026-12-21). A resize by hand never moves the edge that is not dragged, also on a frame docked to the bottom.
- Alignment (2026-12-15): frames placed by code (at startup, after a display or DPI change) were left a few pixels apart by config edits and DPI rounding, as snapping only acts on a drag. After placing frames, each edge within 8 px of a work-area edge or of an edge of a frame aligned before it moves onto it; a moved frame saves its new offset and size. Parked, minimized and hidden frames stay put. It runs on every placement. The half-width line is not a snap target: Jason wanted it once, for his layout of 2026-12-15, not as a rule.
- After display placement settles, check physical bounds and window and WPF DPI even for hidden frames. Ignore minimized height, allow 16 px for alignment and reload frames at most once per 30 seconds without changing saved geometry or monitor assignments.
- Location profiles: each frame keeps a profile (monitor, offset, width, height) per display setup (the set of connected EDID ids with each one's resolution and scaling). On a setup change, save the current profile for the old setup. Restore only the saved offset and size for the new setup, and only if the assigned monitor is absent from either setup. Keep the monitor assignment, including manual moves made while another screen was unplugged. If no profile exists, use the rules above. The last setup is stored in config.json, so a change while the app is closed is handled at the next start.

## Frames

### Look

- File items look like Windows desktop icons (font, size, text shadow). Names have no blurred shadow copies (they lagged the animations).
- Views like Explorer's, from View in the title-bar menu: Icons (sizes), List (16 px icon, columns filled top to bottom, scrolls sideways) and Details (Explorer rows and headers). Config: ShowInGrid, ShowAsList. Ctrl+scroll steps through Details, List, then the icon sizes.
- Hover and selection use Explorer's dark-mode greys (#4D4D4D, #777777) in the dark theme and a see-through light blue in the light theme.
- Every frame shows hidden files and file extensions; no setting.
- Minimize and expand are instant; "Animation speed" sets only the hover fade.
- Theme: Settings > Options > Theme (Follow system, Light, Dark; default Follow system). It covers Settings, Frame Settings, About, the colour picker, native menus and the tray menu; frames themselves are not themed. Dark dialogs use own Windows 10 style templates (DarkLook.xaml); native menus use uxtheme's undocumented dark mode (Windows 10 1903+).
- Settings > Arrange frames... (2026-12-21) shows the screens with every frame: drag to move, drag the corner to resize (with the same 8 px snapping), type X, Y, width and height (pixels), and align, distribute or match the size of the selected frames as in PowerPoint (one selected aligns to its screen's work area, several to each other; matching takes the first selected). Changes apply at once and are saved like a move by hand; a move that would put a frame's centre off every screen is refused.
- Settings has the Fluent look of the HTML frames (WPF UI controls in cards, light or dark; Jason, 2026-12-19) and lists every frame in two columns with its type and a chevron. Select a row to open Frame Settings. Both dialogs size to content up to the work area height. Frame Settings uses four equal columns with inline controls and a bottom action row. "Save current style as default style" copies the first frame's style into the defaults for new frames (all frames share one style); "Default frame style" opens the sample frame; there is no Reset. Frame Settings has the same look, laid out as four cards (Miscellaneous, Title bar, File items, Window), with an "Edit several frames at once" card on top: tick other frames (or "All other frames") and they take this frame's style now and on every change (not position, size, title text or folder; hidden when there is one frame or for the default-style sample). Frame Settings applies changes live and has no Revert. "Show edge" is a switch in the title-bar menu.
- About shows one licence line, "Based on DeskFrame. Copyright (c) 2025 PinchToDebug. MIT License.", with no link.

### Title bar

- The title shows the folder the frame shows: a subfolder's name after opening it, the frame's folder name after Back, following renames. At the frame's own folder a custom title (Frame Settings) wins; file frames keep their name. Change folder (and Pick folder for a missing folder) resets the title to the new folder's name.
- Double-clicking the title bar opens the shown folder in Explorer (a file frame's shortcuts folder). The chevron minimizes. Double-clicks on the title bar's own controls are ignored.
- The title-bar right-click menu is the frame's own native Win32 menu, with toggles as check marks. The frame moves only by its title bar.

### Folder behaviour (like an Explorer folder window)

- Double-clicking a folder opens it inside the frame. Back and Alt+Up never go above the frame's own folder.
- Right-clicking empty space shows Explorer's menu for the folder background (the folder view's IContextMenu with its extensions), with the frame's View, Sort by, Group by and Refresh on top. Right-clicking items shows the shell menu for the whole selection.
- Focus: clicking a frame gives it the keyboard until you click elsewhere; it stays at desktop level. Hovering does not take the keyboard. The selection stays when the mouse leaves or another window gets focus.
- Keys: Delete, Shift+Delete, Ctrl+C, Ctrl+X, Ctrl+V, Ctrl+A, Ctrl+Z, Enter, Backspace, Alt+Left, Alt+Up, arrows, Home, End, F2, F5, Alt+Enter, Shift+F10 and the menu key, Ctrl+Shift+N. File operations go through the shell (Recycle Bin, confirmations, conflict dialogs). Ctrl-click and Shift-click select; renaming also works from the menu.
- Rename (F2 or the menu) ends with the typed name on Enter or on a click anywhere else: in the frame, on another window, the desktop or another frame (#62). Esc cancels. An unchanged name only closes the box; a rename that fails keeps the old name and adds an error to state.json (no dialog, so the box never stays open). A committed rename clears the box and the item it renamed, so no hidden box keeps the keyboard and Ctrl+Z undoes the rename at once.
- Typing opens the frame's filter box (not Explorer's type-to-select). Backspace edits the filter while it has text, otherwise goes Back.
- Dragging on empty space draws a selection box. Drag-out acts on the whole selection.
- Drops follow Explorer: same drive moves, another drive copies, Ctrl copies, Shift moves, right-drag shows Copy/Move/Create shortcut. File frames make shortcuts for drops and pastes.
- Ctrl+Z: Explorer's undo history is not reachable from another process, so frames keep their own undo for rename, new folder, paste and drops. Delete is not undone (no public API; use the Recycle Bin). The frame's undo wins over the filter box's text undo, so a rename that a click elsewhere committed is undoable at once; Ctrl+A/C/X/V still edit the filter text. HTML frames and an open context menu keep their own keys.
- The ~1 s delay of a right-click on empty space comes from AMD Software's menu extension (atiacm64.dll, CLSID {5E2121EE-0300-11D4-8D3B-444553540000}). Not fixed in code; Jason can block it (Shell Extensions Blocked key in HKCU).

### Group by

- Group by sits next to Sort by (title-bar menu and empty-space menu): (None, the default), Name, Date modified, Date created, File type and File size, with its own Ascending/Descending. Picking a date key starts newest first, the others ascending. Saved per frame (groupBy, groupDescending); HTML frames have none.
- Groups are Explorer's: A - H, I - P, Q - Z; Today, Yesterday, Last week and so on; Tiny, Small and so on; Windows type names. Folders are grouped like files, and Folder order applies inside each group.
- Under File size, folders go by their size, so sizes are then worked out in every view. With Frame Settings' folder size check off, or until a size is known, a folder is in "Unspecified".
- A header shows the name, the item count and an arrow. A click selects the group (Ctrl adds), a double-click or the arrow collapses it. Collapsed groups are saved per frame by group (collapsedGroups), so they stay collapsed in subfolders and after a restart.
- All three views group. A grouped List view stacks the groups, flows the items across in aligned columns and scrolls up and down.
- List columns have a fixed width (2026-12-23): one column per 300 of frame width, at least one, whatever the names' lengths; a longer name ends in an ellipsis. This holds grouped or not.
- Arrow keys and the selection box skip collapsed items; Ctrl+A selects everything; the filter box hides empty groups.

### Folder loading

- Items show in one batch: names at once, cached icons at once, a generic icon until the real one arrives from a worker thread (STA, 2-4 threads).
- Icon cache in memory and in `iconcache.bin`: 20 MB, least used dropped, entries of deleted files pruned. A cached icon is fetched again once per session at low priority and swapped if it changed.
- Files whose icon comes from their type share one icon. Per-file icons: shortcuts, .exe, .ico and similar, types with a thumbnail or icon handler or a `%1` default icon, folders with a desktop.ini, and all folders above 32 px.
- After a folder loads, its direct subfolders' icons load at low priority (up to 50 folders, 200 items each).
- File changes are debounced (150 ms) and update only what changed.
- Folder sizes are worked out in the background, only while Details view is shown or the frame is grouped by size.

### HTML frames

- Frame kind `html` (FrameConfig.Kind; folder and file frames are `folder`) shows a local .html file or an http(s) URL (FrameConfig.Source). Added from the tray: "Add HTML frame" asks for the file or URL (text box and Browse).
- Engine: WebView2 (Edge, ships with Windows 10/11). WebView2 cannot draw in the layered see-through windows of folder frames, so HTML frames use an opaque window. A page with no background colour shows the app theme's background (dark grey or white). A missing WebView2 Runtime shows a message in the frame and an error in state.json.
- Same title bar as other frames: move, lock, minimize, parking and location profiles work the same. Title: the custom title if set, else the page's `<title>`, else the file name or host. Back and Alt+Left use the page history. Double-clicking the title bar shows a local file in Explorer and opens a URL in the default browser.
- The title-bar menu hides folder-only items (Sort by, Group by, View, Open folder, the file counts) and adds "Change file or URL...", Refresh and "Remember last page". Change file or URL resets a custom title, like Change folder. The new texts are English in all languages.
- No typing: a page cannot get the keyboard while its frame is a child of the desktop window (Explorer's process); every way of moving the focus into the page failed. A normal window while in use worked but flashed when it left the desktop layer. So pages can be clicked, scrolled and read, not typed into. F5 and Alt+Left work on the title bar.
- Links and pop-ups open in the frame; Ctrl+click on an http or https link opens it in the default browser (Jason, 2026-12-15). Text can be selected and copied (Ctrl+C, and a right-click menu that offers only Copy, Copy link address and Select all; no other default page menu, no DevTools; the page's own right-click handling still works) (Jason, 2026-12-19). Ctrl+scroll zooms the page; the zoom is not saved.
- Reload: a local page reloads when a file in its folder changes (its own file, styles, scripts); Refresh in the title-bar menu and F5 reload any page. A minimized frame suspends its page.
- After a restart a frame opens its source, or, with "Remember last page" (per frame, off by default), the last page it showed (not the scroll position).
- Frame Settings applies only to the title-bar look; idle opacity does not apply (window opacity needs a layered window). The page keeps a 5 px edge so the frame can still be resized.
- WebView2 keeps cookies, logins and cache in one `webview2` folder in the data folder, shared by all HTML frames.
- .hta files (HTML Applications) show as HTML pages (WebView2 would download them; Browse lists them too). A local .hta page, and only that, gets the HTA bridge: a `window.ActiveXObject` stand-in with Scripting.FileSystemObject (FileExists, OpenTextFile for reading: ReadAll, Close), WScript.Shell Run (without waiting) and MSXML2.ServerXMLHTTP / XMLHTTP (no CORS limits, ServerXMLHTTP's User-Agent). Other ActiveX objects throw. This is the trust Windows gives a double-clicked .hta. Calls are synchronous on the UI thread, so a slow request briefly freezes all frames. Not mshta: the IE11 engine lacks modern JavaScript and CSS.

- Web data without CORS (2026-12-07): HTML pages are not allowed to read other sites unless the site sends a CORS header. One exception, for hourly exchange rates: requests to `https://query1.finance.yahoo.com/v8/finance/chart/...` (and query2) are fetched by the app and answered with `Access-Control-Allow-Origin: *`. No other address (`HtmlSource.IsAllowedWebData`). A failed fetch gives the page a 502 and adds an error to state.json. Yahoo's feed is unofficial and may stop working. `examples/aud-cny.html` is the page that uses it.
- GitHub data (2026-12-15): `examples/ai-math-github.html` shows one list, no tabs: big news of the last 7 days from OpenAI, Anthropic, Google and Lean, newest first, labelled by source. Fluent 2 (Windows 11) design with little text, light or dark as the system setting (prefers-color-scheme) (Jason, 2026-12-15; it replaced Material 3 the same day): a title bar with a subtle refresh icon button, then a card of one-line list rows, each a source logo (the GitHub picture of the source's first organisation, the initial if it does not load), a short headline (a paper group, a repository or project name), the full About (the repository's GitHub description, a project's statement or an announcement's summary; Jason, 2026-12-15) and where it is with its age; the About is folded under the headline by default and opens with the item's expand arrow (Jason, 2026-12-17); an announcement item's arrow also opens its papers, which then replace an About that only lists them; below this week's items, an "Earlier" subheader shows the latest item (of the last 90 days) of each source with nothing this week, so OpenAI, Anthropic, Google and Lean always show (2026-12-15); both parts newest first; and an announcement's papers open with its expand button; the footer shows only the update time or a warning. Three kinds of item: (1) OpenAI's announcements in `openai/math/history.md` (a `## Month D, YYYY` section with a "New Results" heading; fixes are routine), with the new papers it adds: the `preprints/.../paper.pdf` links whose folder is dated up to 3 days before it, or else the results it names in italics. Each group of papers in a section (a paragraph that starts with an italic name, such as *Diophantine problems*, and its `- ` list of papers) is its own item, named by the group, with its papers' titles as the About, so a paper such as "The abc conjecture" shows without opening the list (Jason, 2026-12-15: the abc and Beal papers were hidden under "12 new papers" and "5 new papers"); a group of one paper shows its description; a section without groups stays one item; (2) Anthropic's new projects in `anthropics/formal-math`: a row added in the last 7 days to its README's project table (one project per row), dated by that README commit; (3) maths or Lean repositories (Lean, theorem, prover, formal, math, olympiad or conjecture in the name, description or topics; not "proof" alone, which also takes cryptography such as anthropics/FlashProve) created in the last 7 days with at least 100 stars in the GitHub organisations openai, anthropics, google, google-deepmind, leanprover and leanprover-community. Jason's decisions: maths and Lean only (not the labs' other news); no Lean or mathlib version releases; no commits, topic searches or watch list; of his examples of big news, only OpenAI's GitHub (papers and announcements in openai/math), not personal sites or repositories outside these organisations; Anthropic and Google are watched too (2026-12-15): Google DeepMind keeps no announcements file, so its maths news on GitHub is its new repositories. The sources, announcement files, project repositories and star threshold are in `examples/ai-math-github.config.js` next to the page (HTML frames cannot take typing; saving the file reloads the page). GitHub's REST API and raw.githubusercontent.com send CORS headers, so the page needs no app change and no token; one refresh is one search (GitHub allows 10 a minute per IP), the raw files, and for formal-math one request plus one per README change, newest first, until one older than 7 days has given a project. The unauthenticated limit (60 requests an hour) is per IP and shared with test runs on the same PC: a test burst can make the live frame warn "rate limit" until GitHub's hourly reset. It refreshes every 3 hours, keeps the list in localStorage so a reload or restart does not fetch again (a change to the settings or to the page's FORMAT number fetches at once), and after a failure keeps the last list and tries again in 30 minutes; a source that fails shows a warning with the rest of the list, and so does a source whose layout no longer fits (history.md with no dated sections or no results, a README with no project table), instead of dropping out quietly.
- Codex usage page (2026-12-21): `examples/codex-usage.hta` has the Claude usage page's layout. `examples/codex-usage.ps1` reads the weekly and 5-hour limits from `codex app-server` (`account/rateLimits/read`, Codex's own sign-in; no token is read by the page or the helper) and adds up this PC's tokens of the last 7 days (uncached input and output) from the session files in `CODEX_HOME`. Not used: `account/usage/read`, whose daily counts were still empty after use the same day. Not counted: cloud tasks and other devices.
- HTML frame style (Jason, 2026-12-19): every page follows `docs/HTML-FRAMES-STYLE.md` (Fluent 2 colour set, header with the refresh button at the top right and the update time in its tooltip, one Fluent tooltip card, no scrolling, no gaps or edges between frames); `examples/frame-template.html` is the starting page. A frame's title bar in the theme's own colours (dark #292929, light #EBEBEB at 90%) switches with the light/dark theme; any other colour a user picked stays. The page's own light/dark follows the app's Theme setting too. Settings uses the same colour set.
- CPU Monitor (2026-12-23): `examples/system-monitor.hta` shows CPU usage and the 12 busiest programs by CPU. A single hidden `examples/system-monitor.ps1` samples every 3 seconds and writes `.local/system-monitor.json`. Sampling pauses while minimized and stops when the frame is removed or DeskPortals exits.
- Calendar and Claude usage pages (2026-12-18, chosen without asking; both are `.hta` pages because they need the HTA bridge): `examples/calendar-today.hta` shows today's events in Melbourne time (the calendar itself is in London time) with a countdown to the next one, read from Google Calendar's "secret address in iCal format" (ServerXMLHTTP, so no CORS limit; repeating events are expanded in the page). The address is one line in `examples/calendar-today.secret.txt`, which git ignores (`examples/*.secret.*`); the page shows where to paste it while the file is missing. `examples/claude-usage.hta` starts `examples/claude-usage.ps1` (hidden), which adds up the last 7 days' Claude Code tokens (today rightmost, as on the Codex page; 2026-12-21) from the local transcripts in `projects/**/*.jsonl` of the Claude config folder and writes `.local/claude-usage.json` (git ignores `.local/`; not in `examples/`, which the frame watches). The weekly limit's percentage comes from `claude -p "/usage"`, which the helper runs on each refresh (Claude Code's own sign-in; no token is read, passed or stored by the page or the helper; Jason signed in with `claude auth login` on 2026-12-18 because the CLI's login had expired). If that fails, the helper falls back to Claude Code's saved reading in `.claude.json` (`cachedUsageUtilization`), which is old unless Claude Code fetched recently: the page shows a percentage only for the current week and says so when it is missing. The reset time is that cache's weekly reset rolled forward in 7-day steps (it matched the live value on 2026-12-18). Not read: claude.ai chats, other devices, cloud sessions.

## Removed

- DeskFrame's updater, "Check for updates", AutoUpdate toggle and "Export settings" button; upstream issue templates.
- Tray menu: version item, Visit github. Frame: loading ring, hidden-files and file-extension icons and settings, the last-accessed row, Reload in the frame menu.
- Settings footer (Ko-fi, DragWin and Everything Quick Search tiles, "Made with") and the Ko-fi badge in Frame Settings.
- "Text shadow color", "Open folder inside window" and the Settings Shortcuts box.
- Shortcuts: Alt while moving (stick with a gap), Alt + drag (reorder), scroll on the title bar (bring forward / send back), double-click on the title bar to minimize.
- Sort by > Custom and all custom item order code.
- The Claude usage meter (frame kind `meter`, #46): removed because the desktop app does not run status lines and no other source works unattended. To bring it back, start from the revert of #46.
- Upstream audit (2026-11-23): auto expand on hover, double-click on the desktop to hide all frames, the virtual desktop filter, grayscale (with "only when inactive", gray level and the shader), resize width to fit icon size (with the scrollbar reserve), hiding title-bar icons when inactive, Settings' "Reload all frames" button (the CLI `reload` stays), and the Show/Hide files regex filters. The VirtualDesktop and H.Hooks packages went with them, and every unused Lang.resx string.
- Kept in that audit: the first-drop particle effect, idle opacity with the hover fade, the position and size fields in Frame Settings, and Settings' Manage frame menu.

## Build, CI and distribution

- Pipeline (`.github/workflows/build.yml`): a pushed `feature/`, `fix/`, `ci/` or `docs/` branch is tested together with `master`; the workflow opens its pull request (or uses the open one), merges it, replaces the `latest` release and installs it on Jason's PC. `wip/` branches are only tested; draft pull requests are not merged (mark ready, then re-run). If `master` moves during a run, the run starts again. A merge made by hand also releases and installs. GitHub's own auto-merge needs a paid plan on a private repo, so the workflow merges itself.
- Install: a self-hosted runner on Jason's PC (`tools/setup-runner.ps1`; HKCU Run value `deskportals-runner`, as Jason, not elevated) runs `tools/get-latest.ps1`, which restarts DeskPortals. A build that does not answer `deskportals-cli` is rolled back with config.json, not retried, and fails the run (GitHub emails). At logon the runner first installs a missed build. The runner runs whatever a workflow in this repo asks of it, so the repo stays private.
- CI build and checks: one job on `windows-latest`: unit tests, a Release publish (MSBuild; the COM reference that once required it is gone, and `dotnet build` works locally with `tools/build-local.ps1`), the NativeAOT CLI, `ci/smoke-test.ps1` (DeskFrame import, config.json, state.json, CLI; no monitor unplugging) `ci/ui-check.ps1` (UI Automation on the runner) and `ci/html-check.ps1` (HTML frames). Docs-only changes (`**.md`, `docs/**`) and example pages (`examples/**`, used by no build or check) merge without a build.
- Builds are not CI artifacts (the artifact storage quota is counted in GB-hours per month and ran out on 2026-11-17). Each merged build replaces the exe files on the `latest` prerelease; `tools/get-latest.ps1` installs it. Smoke-test data is uploaded only when a run fails (3 days).
- Unsigned builds; exe size (about 82 MB zipped) left as is.
- Compiler warnings (mostly nullable, from upstream): fix only in code we touch; no project-wide cleanup or suppression.
- Branches and PRs: see `CLAUDE.md`. Testing on Jason's PC: see `docs/TESTING.md`.

## Coding preferences

- ASCII hyphen-minus only in all output and files; no en or em dashes.
- Minimal, surgical changes; match existing style; no speculative features or abstractions.
- State assumptions; ask when unclear; define verifiable success criteria per step.

## Changelog

- 2026-11-04: plan agreed; Windows CI, rename, JSON config and import, control API, monitor parking (#1-#11); smoke test (#12).
- 2026-11-05: CLI move refuses off-screen positions; explicit actions save the spot; Preferred screen (#21); location profiles (#22); single instance (#28).
- 2026-11-16: UI review removals (#29); UI checks on the CI runner.
- 2026-11-17: builds move from artifacts to the `latest` prerelease (#30, #31).
- 2026-11-18: animation lag fix (#34); native title-bar menu, desktop-icon look, standard dialogs, theme, Show edge, Explorer views and folder menu, shortcuts removed, title follows the folder (#36-#45); usage meter added and removed (#46, #47).
- 2026-11-19: frames act like Explorer folder windows: focus and keys (#49), selection box (#50), drop rules (#51). F2 and Ctrl+scroll return.
- 2026-11-23: app data next to the exe (#53); folder loading (#54); title-bar double-click opens Explorer (#55); custom order removed (#56); leftovers and their config keys removed (#57); file rewritten as current state with a lessons section.
- 2026-11-23: HTML frames, a WebView2 page in a frame (#59); a frame's size is saved after a resize by hand (#60).
- 2026-11-23: a rename ends with a click elsewhere or when the frame loses the keyboard, as in Explorer (#62).
- 2026-11-23: HTML frames show .hta files, with an ActiveX stand-in for file reads, Run and HTTP (#64).
- 2026-11-23: a rename committed by a click elsewhere is undoable at once: the committed box is cleared, and Ctrl+Z reaches the frame's undo before the filter box's text undo.
- 2026-11-23: the name people read is DeskPortals; file and technical names stay lowercase.
- 2026-11-23: upstream audit removals and unused Lang strings removed (#63).
- 2026-12-07: HTML frames let pages read Yahoo Finance chart data (hourly AUD/CNY example page, `examples/aud-cny.html`).
- 2026-12-07: Group by next to Sort by, with Explorer's groups and headers; frames take keys from their first click.
- 2026-12-07: one pipeline from a pushed branch to the installed build, with a self-hosted runner on Jason's PC.
- 2026-12-14: example HTML frame page for AI maths progress on GitHub (`examples/ai-math-github.html`).
- 2026-12-14: the AI maths page lists active established repositories to watch, and copies its settings with the clicks applied.
- 2026-12-14: changes to `examples/**` merge without a build, like docs.
- 2026-12-15: frames snap to work-area edges and to other frames' edges while moved or resized by hand.
- 2026-12-15: frames line up exactly (edges within 8 px meet) at startup and after display changes.
- 2026-12-15: Ctrl+click on a web link in an HTML frame opens it in the default browser.
- 2026-12-15: the AI maths page shows each group of papers in an OpenAI announcement as its own item, with the papers' titles as the About.
- 2026-12-17: the AI maths page folds each item's About under its headline; the expand arrow opens it.
- 2026-12-18: example HTML frame pages for today's calendar (`examples/calendar-today.hta`) and Claude usage (`examples/claude-usage.hta`).
- 2026-12-19: HTML frames: text selection and copy (Ctrl+C, right-click Copy). Claude usage helper keeps the live /usage reading when .claude.json cannot be read (reset time from the /usage text; retries the read) and records why /usage failed (`liveNote`, shown in the tooltip).
- 2026-12-19: Settings window restyled like the HTML frames, one list of frames, "Save current style as default style", Reset default style removed; the title-bar chevron no longer turns for 20 seconds when a locked frame loads.
- 2026-12-19: title bars follow the light/dark theme; Settings and pages use one colour set; HTML frame style saved in `docs/HTML-FRAMES-STYLE.md` and `examples/frame-template.html`.
- 2026-12-19: Frame Settings restructured into cards; multi-frame editing added.
- 2026-12-21: example HTML frame page for Codex usage (`examples/codex-usage.hta`).
- 2026-12-21: a slow drag no longer sticks to a snapped edge; dragging the bottom edge of a bottom-docked frame no longer moves its top.
- 2026-12-21: the Claude and Codex usage pages use their own colours; every other HTML page's accent is grey or white. The Codex helper reads the saved CODEX_HOME when the app's environment is older.
- 2026-12-21: both usage charts mark the weekly reset day with a dashed line before its bar; the calendar page looks 7 days ahead, as its week bar shows.
- 2026-12-21: the usage pages fit small frames: narrow ones shorten the texts, short ones drop the chart, then the meter.
- 2026-12-21: example HTML frame page for Melbourne weather (`examples/weather.html`): Open-Meteo, no key; icons instead of words: now, today's rain chance (rain icon), and one hourly temperature line coloured cool to warm for the next 24 or 168 hours, with dates along the 7-day axis; no wind.
- 2026-12-21: Settings > Arrange frames (layout preview, X/Y/W/H, PowerPoint-style alignment).
- 2026-12-21: AUD to CNY, calendar, AI maths and the frame template adapt to small frames (down to 160x72 page size), done by Codex and reviewed.
- 2026-12-21: installs ask the app to quit (`deskportals-cli quit`) so no dead tray icon is left; the usage pages' reset line sits in the middle of the gap between bars.
- 2026-12-23: the task board flags a running task with no update for 3 hours as stuck, keeps the last result while the record file is being written, and runs its helper only when a watched file changes (at least every 5 minutes) (T-089).
- 2026-12-23: the task board's dot for waiting and to-review tasks blinks once a second in two steps instead of fading (the fade kept the GPU redrawing all the time, about 30% of one core), and the board looks at its files every 5 seconds (T-097).
- 2026-12-23: example HTML frame page for CPU usage and the busiest programs (`examples/system-monitor.hta`, T-096).
- 2026-12-24: HTML frames stay above folder frames so overlapping pages remain clickable. Stacking within each type stays unchanged (Jason, T-105).
- 2026-12-24: Frames keep their assigned screen across primary display, resolution and scaling changes. Reconnecting a screen restores saved geometry (T-119).
- 2026-12-26: Reload frames that retain the wrong size or DPI after a display change (T-119). Accepted after a screen on and off with frames correct; the automatic reload has not been triggered on the real PC.
- 2026-12-27: the public repository keeps only the AI maths page and the frame template in `examples/`; all other pages, which may show personal data, stay on the PC that uses them and are ignored by git. History is not rewritten (Jason, T-148).
- 2026-12-27: a frame ignores a second right-click menu (or shell key) while one is still open or filling. The second one released the first one's shell objects, and choosing an item then crashed the app (T-157).
- 2026-12-30: Made each frame row clickable and moved layout and style actions below the card (T-207).
- 2026-12-30: Settings and Frame Settings fit a 1536 x 824 DIP work area with scrolling reserved for overflow (T-207).
