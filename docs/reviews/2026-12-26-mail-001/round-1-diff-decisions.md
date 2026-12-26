# MAIL-001, diff review round 1 (2026-12-26)

Reviewer: in-session Anthropic subagent, correctness only. 616 s, 202,008 tokens, 13 findings, 12 of them reproduced by
the reviewer. Found with DevExpress 26.2.3 on copies of the source files.

| # | Severity | Finding | Decision |
|---|---|---|---|
| 1 | High | To One File gives every letter the header and footer of the first record | Taken: `HeaderFooterLinkToPrevious = false`, test |
| 2 | High | A continuous section break breaks the page layout in To One File (T1232813) | Taken: start types are set again after the merge, test |
| 3 | Medium | Numbered lists and page numbers run on across letters | Taken, test. NUMPAGES still counts the whole file: MAIL-002 |
| 4 | Medium | Empty Excel rows (`;;`) become blank letters | Taken, test |
| 5 | Medium | An unclosed quote in a large CSV fails without a message | Taken: the message is cut at 100 characters, test |
| 6 | Medium | A line break in a column name gives an empty merge field | Taken: spaces, also for query columns, test |
| 7 | Medium | Cancel does nothing while the file is being saved | Taken: written beside the target and moved, so a cancel leaves nothing behind, test. The export itself still runs to its end |
| 8 | Medium | The preview can differ from the choices on screen | Taken: the choices are locked while reading |
| 9 | Low | Browsing records marks the document as changed and fills the undo list | First half taken; undo: MAIL-002 |
| 10 | Low | Opening a template with records loaded shows the saved values | Taken, checked in the app |
| 11 | Low | Two windows overwrite each other's settings | Taken: settings are read again before each change |
| 12 | Low | `datetimeoffset` format, dates in file names, `sep=;` line, blank lines inside quotes | First three taken, tests; blank lines: MAIL-002 |
| 13 | Low, unverified | PostgreSQL `timestamptz` comes out in UTC | Taken: UTC values become local time, test on the conversion only |

## Fixed after the last review

All of the above; no reviewer has read these fixes. Tests: 71 passed, 0 failed. Browsing, saving and reopening a template,
and the ribbon page in a light and a dark theme were checked in the running app.
