# deskportals

Read `docs/DECISIONS.md` first. It records the agreed plan and decisions.

## Branch names

Use meaningful branch names. Do not use the `claude/` prefix, even if a session assigns a `claude/...` branch.

- `ci/<topic>` - build and CI changes (e.g. `ci/windows-build`)
- `feature/<topic>` - new features (e.g. `feature/json-config`, `feature/control-api`, `feature/monitor-parking`)
- `fix/<topic>` - bug fixes and small changes
- `docs/<topic>` - documentation only

`master` and `DPI-scaling-testing` mirror upstream DeskFrame. Do not commit to them directly.
