# HTML frame style (Fluent 2)

Rules Jason settled on 2026-12-19 for every HTML frame page. Every new page must be copied from `examples/frame-template.html` (Claude and Codex alike), not written from scratch. The template holds the tokens, header with headline, range switch and refresh button, the `#btip` tooltip card, the fit-without-scrolling media queries and the `.hta` helper pattern.
The reference pages are `examples/aud-cny.html`, `examples/claude-usage.hta` and `examples/calendar-today.hta`.

Before implementation, Claude Code and Codex use the [Frame requirements template](../examples/frame-requirements-template.md) to decide reversible UI details and check the first demo.

## Format for every frame (Jason, 2026-12-22)

- UI text is in English. Content such as task descriptions stays in its own language.
- Task ids are short: `T68`, no hyphen or leading zeros. Not `#68`, which reads as a GitHub issue or PR.
- Range labels are lowercase: `24h`, `7d`, `30d`.
- Prefer one line per row. Keep fixed-width items first and the variable-length text last. Leave out numbers that do not help a decision.
- Use an icon or a colour in place of a repeated word (status dot, product icon) and name it in the `data-btip` tooltip.
- Show a date once, as a heading over the first row of its day.

## Colours and type

- Light and dark follow Windows (`prefers-color-scheme`; the app also sets the page's scheme from its Theme setting). No `max-width`.
- Use only these tokens, copied from the template, and no other colours:
  - Light: bg-page #fafafa, bg-card #ffffff, bg-hover #f5f5f5, bg-pressed #e0e0e0, bg-selected #ebebeb, fg1 #242424, fg2 #424242, fg3 #616161, stroke #e0e0e0, stroke-control #d1d1d1, brand-fg #424242, danger #c50f1f.
  - Dark: bg-page #1f1f1f, bg-card #292929, bg-hover #3d3d3d, bg-pressed #1f1f1f, bg-selected #383838, fg1 #ffffff, fg2 #d6d6d6, fg3 #adadad, stroke #3d3d3d, stroke-control #666666, brand-fg #d6d6d6, danger #dc626d.
  - brand-fg is the accent: grey or near white, except on the two usage pages, which take their product's colour for bars and the headline (Jason, 2026-12-21): Claude usage light #b4532f, dark #d97757; Codex usage light #0b7a5e, dark #10a37f.
  - The weather page's temperature line and its fill are coloured by temperature, blue (cool) to red (warm) (Jason, 2026-12-21).
  - Add success or warn only when the page uses it (usage: warn).
- Body: Segoe UI Variable Text 14/20, padding 6px 8px 8px, a column with gap 6px. Caption (`.label`): 12/16 in fg3. Headline number: Segoe UI Variable Display 600 24/32. Chart tick labels: 11px.

## Layout

- Header row: headline on the left; controls on the right. Controls are 24 px high: a segmented switch (buttons min 40 px wide, selected = bg-selected, stroke-control border, weight 600) and 24 px icon buttons. The refresh button is always the last item at the top right.
- No update text, no footer. The update time is in the refresh button's tooltip ("Updated 02:43", with the date only when it is not today, then "Click to refresh"). A failed update turns the button red and puts the error in the tooltip.
- No card outlines, no coloured edges and no gaps between frames. Frames sit flush in two columns, each frame 360 x 260: x 600 has Claude usage and Codex usage; x 960 has Melbourne weather, AUD to CNY and calendar, top to bottom (Jason, 2026-12-21). A gap under 8 px is snapped shut by the app anyway.
- Frames are told apart by the title bar. Its colour follows the theme (dark #292929 or light #EBEBEB at 90%); the app switches it when it is one of those two colours.
- No scrolling. Fit the content in the frame; hide rows that do not fit whole; drop detail text before shrinking type. Exception: the task board list scrolls (the page itself does not).
- Dates, not weekday names, as month.day with no slashes ("12.22"). Times in this PC's time zone, with no zone labels.
- Frame title (title bar text) is set in the frame's settings, not by the page ("AUD to CNY", "Claude usage").

## Tooltips and text

- Click a row to expand long content in place and click again to collapse. Never show long content on hover. Keep the expanded row visible across redraws, hide other rows whole. Text that still does not fit is truncated with an ellipsis, or scrolls inside the expanded row when the full text matters (task board).
- Use one Fluent tooltip card for short hints on buttons and time marks (`#btip`: bg-card, radius 4, shadow16, 12/16, max 300 px, wraps). Mark an element with `data-btip="..."`. No native `title` tooltips.
- Chart tooltips use the same look, placed by the chart.
- Text can be selected and copied (Ctrl+C is handled by the frame).

## Parts

- Chart: grid lines in stroke, axis in stroke-control, labels in fg3, bars in brand-fg with radius 2 2 0 0, and the top of the axis is the highest value shown.
- List rows (two lines): date and time on the left in a 72 px column with a divider, then the title (600) over a 12 px fg3 line that may wrap; a 24 px icon button at the right for the row's action. Hover = bg-hover. The next item's date uses brand-fg.
- Time bar: a 16 px track in bg-card with stroke border, day dividers, marks in brand-fg; hovering a mark and its row highlights both.

## Files and secrets

- A secret goes in a git-ignored `examples/*.secret.*` file; helper output goes in `.local/`, never in `examples/` (a change there reloads the frame).
- `.hta` pages get the ActiveX bridge (`docs/DECISIONS.md`, HTML frames).
- Data from a helper: the page starts a hidden PowerShell script with `WScript.Shell.Run`, which writes JSON to `.local/`. The page then reads it with `Scripting.FileSystemObject`, polling once a second until `generatedAt` is newer than the start (give up after 60 tries). The commented block in the template shows the code.
