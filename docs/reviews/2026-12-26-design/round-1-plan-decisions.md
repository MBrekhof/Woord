# Design review, round 1: decisions

- Reviewer: Gemini through `agy`, conversation 4f5d0d06-24cb-44cd-877b-856fa1d36ab6. Wall time and tokens not recorded.
- Counts: BLOCKING 5, SHOULD-FIX 6, ACCEPTED-RISK 1. First round, nothing earlier to check.

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| 1 One route for opening files | TAKEN-DIFFERENTLY | Command line and ribbon go through `OpenFile`; drag-and-drop of files onto the editor is not handled | PDF-001 |
| 2 Form XObjects, scaling, encryption | TAKEN | Confirmed on sample PDFs | PDF-001 |
| 3 Prompt injection through documents and MCP | TAKEN | Document text is marked as data; approval shows server, tool and full arguments; approval for the session only for read-only tools; the tool loop has a cap | AI-001, MCP-001 |
| 4 Tool callbacks on the UI thread, one undo step | TAKEN | Undo behaviour still has to be proved | AI-001 |
| 5 Safe names for one file per record | TAKEN | | MAIL-001 |
| 6 One delegating chat client, swap the inner one | TAKEN | Swapping after registration still has to be proved | AI-001 |
| 7 Stream plain text, render at the end; small default context | TAKEN | | AI-001 |
| 8 Tool names per server, timeouts, dispose | TAKEN | | MCP-001 |
| 9 Three-way connection switch, CSV rules | TAKEN | CSV values stay strings, no opt-in typing until someone needs it | MAIL-001 |
| 10 Word gaps, baselines, columns | TAKEN | | PDF-001 |
| 11 The Excel window must survive closing Word | TAKEN | | XLS-001 |
| 12 Typed SQL | TAKEN-DIFFERENTLY | Every query runs in a transaction that is rolled back, instead of a warning on the first word | MAIL-001 |

Gemini put PDF import near the end of the build order. Claude kept it first, because Martin asked for it by name and the
geometry was the largest unknown.
