# Testing on Jason's PC

Read this before building, testing or merging DeskPortals from Jason's PC. Add new environment facts here at once; they cost the most rediscovery.

## Never

- Never run `ci/smoke-test.ps1` locally: it deletes the app data and `HKCU\SOFTWARE\DeskFrame`.
- Never edit Jason's real config.json while his app runs, and never start his copy from a session; ask Jason to restart it.
- Never spend the unauthenticated GitHub API allowance in tests (60 requests an hour per IP, 10 searches a minute): Jason's live HTML frames on this PC share it, and a test burst makes them warn "rate limit" until the hourly reset (2026-12-15). Test pages against saved or mocked GitHub responses: seed the page's localStorage cache before it runs (CDP `Page.addScriptToEvaluateOnNewDocument`), or serve saved JSON in place of api.github.com. Make at most one live check per change, and only when it is really needed; after a page change reaches the main checkout, the live frame's own reload is that check (read its cache in `D:\Desktop\deskportals-win-x64\webview2`). raw.githubusercontent.com does not count against the API allowance.

## The PC

- Tools: the .NET runtime and a private .NET 8 SDK in `D:\Desktop\deskportals-win-x64\dotnet`. No Visual Studio, no MSBuild, no `gh`.
- GitHub: pushing a branch is enough, the workflow does the rest. For anything else use the GitHub API with the token from `git credential fill` (Jason approved this). The repo deletes head branches on merge; delete a branch only after the merge result says merged. Force-push is blocked: merge, do not rebase.
- The install runner lives in `D:ctions-runner-deskportals` (set up by `tools/setup-runner.ps1`, run from a normal PowerShell window); its logon catch-up writes `catch-up.log` there.
- Jason's copy runs from `D:\Desktop\deskportals-win-x64`, so its config.json and state.json are readable there. `deskportals-cli state` reads the running app through the pipe.
- The Claude desktop app is MSIX-packaged: every process it starts (Bash, PowerShell, terminal tabs) sees a redirected copy of `%APPDATA%`. Data on D: is not redirected. Starting programs through explorer.exe to escape is blocked by auto mode.
- The desktop app does not run status lines; only the `claude` CLI does.
- Monitors vary: usually the laptop panel (LEN-4094) is primary with L24-4C (LEN-67DD) above-left at -396,-1080, so the desktop origin is not 0,0; sometimes only L24-4C runs, at 0,0. Read the monitors from `deskportals-cli state` before any scripted drag or screenshot. The laptop runs at 125% when alone.
- Frames are children of SHELLDLL_DefView, not top-level windows; check placement with screenshots after Show desktop. Check positions in state.json first; take a cropped screenshot only when the numbers look wrong or the check is visual.

## Build and run

- Release build: `tools/build-local.ps1 -Dest <folder>`. It cannot run next to Jason's app (single-instance mutex).
- Debug build, runs next to Jason's app (no mutex): `dotnet build deskportals\deskportals.csproj -c Debug -o <folder> -p:CsWinRTGenerateProjection=false`.
- A build in a fresh folder takes over `%APPDATA%\deskportals` if it still exists: put a config.json with one test frame in the build folder first.
- Every start rewrites the Run key value `deskportals`. After a test run, set it back to `D:\Desktop\deskportals-win-x64\deskportals.exe`.
- Unit tests: `dotnet test deskportals.Core.Tests` with the SDK above.

## UI checks locally

`ci/ui-check.ps1` runs against a local build: back up the config, write one frame "Docs" (with titleText "Docs") pointing at `<scratch>\runner\smoke-docs` (with a.txt inside), set `$env:RUNNER_TEMP=<scratch>\runner`, copy deskportals-cli.exe into the build folder, run it, then restore the config. Its tray check fails locally only (taskbar), and so can "drop: a.txt and the sub folder shown" (also on `master`). To tell a real failure from a local one, run the same check on a `master` build.
- Scripted mouse and keyboard input goes to the desktop if the app has crashed: check that the process is still running before each step (2026-12-07: a stray Ctrl+Shift+N made a folder on Jason's desktop).

## Tips

- Python in Bash heredocs turns `\a`, `\b`, `\t` in Windows paths into control characters. Write scripts with the Write tool and use raw strings or chr(92).
- To time shell context menus, a standalone PowerShell Add-Type script that times each handler's QueryContextMenu works well.
- Menu code can be tested without touching Jason's screen or input: start a small program that links `Util/ShellContextMenu.cs` on its own desktop (CreateDesktop, then CreateProcess with lpDesktop) and post keys to its window (T-157).
- Folder loads (2026-11-23): a reload in a running frame takes 1-6 ms; the first load at app start ~300 ms, mostly the UI thread building windows. `lastLoad` in state.json keeps the startup load until the frame loads again.
