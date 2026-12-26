# Session handoff, 2026-12-26

Branch `feature/ai-mailmerge-pdf`, pushed, not merged into `master`. All 152 tests pass.

## Built

| Card | Commit | What |
|---|---|---|
| DX-001 | `7f27bbc` | DevExpress 26.2.3 |
| PDF-001 | `0601850` | Open a PDF as an editable document (with OCR), export to PDF |
| MAIL-001 | `783c0b9` | Mail merge from CSV, SQL Server, PostgreSQL or SQLite |
| AI-001 | `aa00eda` | Chat and text commands through LLMTornado, several providers |
| MCP-001 | `65db9f0` | The chat can use tools of MCP servers, each call needs approval |
| XLS-001 | `02eec0d` | Excel files in a window (and process) of their own |

`783c0b9` carries the PDF-001 message by mistake; the empty commit `2e63242` has the right text.

## Still to do

- The fixes made after each review were read by no reviewer. Largest: `McpConnection` in `Woord/Ai/McpConnections.cs`, which
  starts the server processes itself.
- Nothing was tried with a real AI provider, a real npm or web MCP server, or a workbook with macros.
- Follow-ups on the board: MAIL-002, AI-002, XLS-002 (a save that fails halfway may lose the file, unverified).

## Good to know

- `docs/design.md` has the decisions (D1 to D9) as built.
- `Woord.exe <file>` opens a document or a workbook, `Woord.exe /sheet` an empty workbook.
- The AI client can be registered once per process, so a test process can have only one `Form1` or `SheetForm`.
- `Woord.Tests.exe --mcp` is a small MCP server, handy for trying the MCP Servers screen.
- DevExpress: `SpreadsheetControl.SaveDocument` leaves `Modified` on; `TryAgain` on a wrong password only counts together
  with `Handled`.
