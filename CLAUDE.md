# deskportals

Read `docs/DECISIONS.md` first. It records the agreed plan and decisions.

## Branch names

Use meaningful branch names. Do not use the `claude/` prefix, even if a session assigns a `claude/...` branch.

- `ci/<topic>` - build and CI changes (e.g. `ci/windows-build`)
- `feature/<topic>` - new features (e.g. `feature/json-config`, `feature/control-api`, `feature/monitor-parking`)
- `fix/<topic>` - bug fixes and small changes
- `docs/<topic>` - documentation only

Do not commit to `master` directly; changes reach it by pull request. `DPI-scaling-testing` is an untouched upstream DeskFrame branch, kept for reference.

## Working rules

- Execute tasks without asking for confirmation; keep going until a decision belongs to Jason.
- Present every decision to Jason in the question widget (AskUserQuestion: up to 4 independent questions per call, recommended option first), not as plain text.
- Small issues with no decision involved: fix them directly.
- After each step, analyse what could be improved, report it and wait for Jason's decision before acting on anything that needs one.
- Once Jason has decided, continue executing right away; do not wait for a further go-ahead.
- Report big updates as an HTML page (the `html-output` skill), not a long chat message.
- Open a pull request per branch and merge it when CI is green. Delete the branch after the merge.

## Cloud and Local sessions

- The Cloud session leaves instructions for the Local session (on Jason's PC) in issue #19, versioned by its first line `Instruction version: N`.
- The Local session polls only that version number (command in the issue), acts once per new version, and replies with one comment `Done vN: ...` or `Blocked vN: ...` on draft PR #24.
- Cloud -> Local push: the Cloud session can also message the Local session directly (allowed by Jason); issue #19 stays the record and the fallback while the Local session is offline.
- Local -> Cloud push: a comment on draft PR #24 (never merged) wakes the Cloud session at once. Keep it short and self-contained.
- After a version's tasks are done, the session that did them updates the issue body: it moves the version to "Done" with its results and, if work is left (for example on-screen checks of PRs merged since), writes it as the next version.
