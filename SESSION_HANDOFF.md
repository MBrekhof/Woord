# Session handoff, 2026-12-27

Everything is on `master` and pushed. All 345 tests pass.

## Next: IMG-001, then IMG-002

Martin wants charts, AI images and outside photos in a document, in this order. The charts are built.

- **IMG-001**, the chat makes an AI image, with a preview (Insert, Again, Cancel). Needs an image model with its own key: Anthropic has
  none, so Martin needs an OpenAI or Google key. No design yet.
- **IMG-002**, a search window for outside photos from Openverse, with a credit line. Read the official terms of Openverse first. The chat
  still never loads a picture from the web by itself (D3). No design yet.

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
| REV-002 | `ff6f2fe` | Fixes from a Gemini review of `c18c39f` |
| MACRO-001 | `4eee4a8`, `149a829` | Macros in C#, with Monaco as code window; fixes from a second Gemini review |
| MACRO-002 | `54c97ec` | `docs/macros.md`: how to write a macro, with nine examples; README |
| DOC-002 | `6286fdd` | MIT licence |
| CHART-001 | `10efede` | Charts in a Word document are shown, and stay when it is saved |
| CHART-002 | the commit "CHART-002: The chat can put a real Word chart in the document" | Three chat tools: a chart from the document, a chart from the merge data, changing a chart |

`783c0b9` carries the PDF-001 message by mistake; the empty commit `2e63242` has the right text. `c18c39f` carries the MAIL-001
message by mistake; the commit after it has the right text.

## Still to do

- AI-004, a question for Martin: while merged data is showing, the chat reads the filled-in values of that one record. Is that wanted?
- Charts, decided by Claude and open for a veto: see the last part of `docs/plans/2026-12-27-charts.md`.
- The chart fixes after the second Gemini review (about 100 lines) were read by no reviewer; they are listed at the end of
  `docs/reviews/2026-12-27-chart-002/round-2-implementation-decisions.md`.
- The charts were tried with a scripted model only, not with a real one, and the saved files were not opened in Word itself.
- Macros, decided by Claude and open for a veto: a small Monaco host of our own instead of a copy of the DevExpress example; Run
  saves the macro first; after a freeze the next window offers the document as it was before the macro.
- The fixes after the second Gemini review of the macros (about 40 lines) were read by no reviewer; they are listed at the end
  of `docs/reviews/2026-12-26-macro-001/round-3-implementation-decisions.md`.
- Martin had the chat write a macro with a real model and ran it: it works. Not tried: a computer without the WebView2 Runtime.
- Martin sends the report in `docs/devexpress-form-location.md` to DevExpress.
- The fixes of REV-002 (about 150 lines, nearly all with a test) were read by no reviewer. The decisions per finding are in
  `docs/reviews/2026-12-26-fixes`.
- The dialogs were checked at a simulated 200%, not on a real screen above 100%.
- The chat works with a real Claude key: Martin had it write a letter. Not tried: a real npm or web MCP server, or a workbook
  with macros.
- Follow-ups on the board: PDF-002 (signature written through typed text), AI-003 (merge field in bold), MAIL-002, AI-002, XLS-002 (a save that fails halfway may lose the file, unverified).

## Good to know

- Charts: `OfficeCharts.Instance.ActivateWinFormsCharts()` has to run before an editor is created, or DevExpress drops the charts of a
  document without a word. `Form1` does it; a new way to start Woord has to do it too.
- Charts: a change to an existing chart is not in Undo and does not set `Modified`. `Edit` in `DocumentTools.Charts.cs` changes a copy and
  swaps it in; use that for every new kind of change.
- `Revisions.Get(range)` misses a revision that is wider than the range.
- A test that calls a tool between `BeginUpdateHeader` and `EndUpdateHeader` hangs.
- `Woord.Tests.exe --resave <from> <to>` opens and saves a file with the real `Form1`, in a process of its own.
- The tests can run in three parts at the same time after one build (`dotnet test --no-build --filter`): Chart, Macro, the rest.
  That takes half a minute. Use `FullyQualifiedName~`; `Name~` finds nothing.
- `docs/design.md` has the decisions (D1 to D11) as built.
- `Woord.exe <file>` opens a document or a workbook, `Woord.exe /sheet` an empty workbook.
- The AI client can be registered once per process, so a test process can have only one `Form1` or `SheetForm`.
- `EditorLocks` reads an internal member of DevExpress to repair the editor after a macro that breaks off; the tests
  `The_editor_works_on_...` fail when an upgrade changes it.
- The examples in `docs/macros.md` are run by `MacroGuideTests`; a new example needs an entry there.
- WebView2: never open a dialog from inside `WebMessageReceived`; the browser control stands still until it returns.
- Monaco: the folder `vs` holds only the files that C# needs, taken from the npm package 0.58.0; `nls.messages-loader.js` is one of them.
- `Woord.Tests.exe --mcp` is a small MCP server, handy for trying the MCP Servers screen.
- DevExpress 26.2.3 loses the place of forms in a PDF; `FormPlacement` in `PdfToDocumentConverter.cs` works around it through
  internal members, so check it at the next upgrade (the tests `Text_in_a_form_...` fail when it breaks).
- DevExpress: `SpreadsheetControl.SaveDocument` leaves `Modified` on; `TryAgain` on a wrong password only counts together
  with `Handled`.
