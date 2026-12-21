# DeskPortals

Read `docs/DECISIONS.md` first. It records the agreed plan and decisions; its "Lessons for future work" section holds the working rules learned so far. Before building or testing on Jason's PC, read `docs/TESTING.md`.

## Branch names

Use meaningful branch names. Do not use the `claude/` prefix, even if a session assigns a `claude/...` branch.

- `ci/<topic>` - build and CI changes (e.g. `ci/windows-build`)
- `feature/<topic>` - new features (e.g. `feature/json-config`, `feature/control-api`, `feature/monitor-parking`)
- `fix/<topic>` - bug fixes and small changes
- `docs/<topic>` - documentation only
- `wip/<topic>` - unfinished work: tested, never merged

Do not commit to `master` directly; changes reach it by pull request. `DPI-scaling-testing` is an untouched upstream DeskFrame branch, kept for reference.

## Working rules

- Execute tasks without asking for confirmation; keep going until a decision belongs to Jason.
- Present every decision to Jason in the question widget (AskUserQuestion: up to 4 independent questions per call, recommended option first), not as plain text.
- Small issues with no decision involved: fix them directly.
- Every new HTML frame page must be copied from `examples/frame-template.html` and follow `docs/HTML-FRAMES-STYLE.md`. This holds for Claude and Codex alike.
- After each step, analyse briefly what could be improved: at most a few lines in the summary, and no extra PRs for anything that needs Jason's decision.
- Once Jason has decided, continue executing right away; do not wait for a further go-ahead.
- Report as a short chat summary (5-10 lines). HTML pages only when Jason asks for one.
- Push the branch and stop: the workflow opens the pull request, merges it when the checks pass, and releases and installs it (`docs/DECISIONS.md`, Build). Push only finished work to `feature/`, `fix/`, `ci/` and `docs/` branches; use `wip/` otherwise.
- The workflow deletes the remote head branch after a merge.
  Local copies remain. After the merge, run `git fetch --prune`, then `git branch -d <branch>` (never `-D`).

## Token budget (Jason's decisions, 2026-11-05)

- One fresh session per task; do not keep a long-running session. State lives in this file and `docs/DECISIONS.md` (and in issue #19 and draft PR #24 only while the mailbox below is in use).
- Use Sonnet for routine work (merges, docs, small fixes, Local test runs); Opus for new features and tricky bugs.
- Trust green CI: a green run means the unit tests and every smoke check passed. Read CI logs only to debug a red run.
- Docs-only changes (`*.md`, `docs/**`) and example pages (`examples/**`) are merged without a build. Batch small docs edits where possible.
- No session merges or watches CI. A Cloud session reviews changes only when Jason asks, from the diff, never from session transcripts.
- On-screen checks: check positions in `state.json` / `config.json` first; take a cropped screenshot only when the numbers look wrong or the check is visual (menus).

## Cloud and Local sessions

Dormant since 2026-11-18: #19 and #24 are closed and all work runs in Local desktop sessions on Jason's PC. The rules below are the fallback if Cloud sessions come back; reopen #19 and #24 first.

- Issue #19 holds the current instruction for the Local session (on Jason's PC), versioned by its first line `Instruction version: N`.
- The Local session works only when Jason asks it to (no polling loop). It reads #19, does the current version, and replies with one comment `Done vN: ...` or `Blocked vN: ...` on draft PR #24 (never merged).
- Nothing auto-wakes the Cloud session. A new Cloud session reads the latest comments on #24 and the body of #19 first.
- The Cloud session may message the Local session directly (allowed by Jason) when one is running; #19 stays the record.
- After a version's tasks are done, the session that did them updates #19: it moves the version to "Done" with its results and, if work is left, writes it as the next version.
