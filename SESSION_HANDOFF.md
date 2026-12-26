# Session handoff, 2026-12-26

Everything is merged into `master` and pushed. All 202 tests pass.

## Built

| Card | Commit | What |
|---|---|---|
| DX-001 | `7f27bbc` | DevExpress 26.2.3 |
| PDF-001 | `0601850` | Open a PDF as an editable document (with OCR), export to PDF |
| MAIL-001 | `783c0b9` | Mail merge from CSV, SQL Server, PostgreSQL or SQLite |
| AI-001 | `aa00eda` | Chat and text commands through LLMTornado, several providers |
| MCP-001 | `65db9f0` | The chat can use tools of MCP servers, each call needs approval |
| XLS-001 | `02eec0d` | Excel files in a window (and process) of their own |
| REV-001 | `c18c39f` | Fixes from two Gemini reviews of all of the above |
| DOC-001 | `f3770ea` | README with two screenshots |
| REV-002 | the commit with this text | Fixes from a Gemini review of `c18c39f` |

`783c0b9` carries the PDF-001 message by mistake; the empty commit `2e63242` has the right text. `c18c39f` carries the MAIL-001
message by mistake; the commit after it has the right text.

## Still to do

- Martin sends the report in `docs/devexpress-form-location.md` to DevExpress.
- The fixes of REV-002 (about 150 lines, nearly all with a test) were read by no reviewer. The decisions per finding are in
  `docs/reviews/2026-12-26-fixes`.
- The dialogs were checked at a simulated 200%, not on a real screen above 100%.
- The chat works with a real Claude key: Martin had it write a letter. Not tried: a real npm or web MCP server, or a workbook
  with macros.
- Follow-ups on the board: PDF-002 (signature written through typed text), AI-003 (merge field in bold), MAIL-002, AI-002, XLS-002 (a save that fails halfway may lose the file, unverified).

## Good to know

- `docs/design.md` has the decisions (D1 to D9) as built.
- `Woord.exe <file>` opens a document or a workbook, `Woord.exe /sheet` an empty workbook.
- The AI client can be registered once per process, so a test process can have only one `Form1` or `SheetForm`.
- `Woord.Tests.exe --mcp` is a small MCP server, handy for trying the MCP Servers screen.
- DevExpress 26.2.3 loses the place of forms in a PDF; `FormPlacement` in `PdfToDocumentConverter.cs` works around it through
  internal members, so check it at the next upgrade (the tests `Text_in_a_form_...` fail when it breaks).
- DevExpress: `SpreadsheetControl.SaveDocument` leaves `Modified` on; `TryAgain` on a wrong password only counts together
  with `Handled`.
