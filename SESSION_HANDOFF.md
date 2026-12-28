# Session handoff, 2026-12-28

Everything is on `master` and pushed; no card is in progress. All 661 tests passed after DATA-003; for MACRO-004, which changes no code of the app, only the macro and XAF tests ran (119, all pass). The branches `feature/ai-mailmerge-pdf` and `feature/macros`
are merged and hold nothing extra. `Woord/Properties/` (a ClickOnce publish profile of Visual Studio) is not in git, and not needed since INST-001.

Martin uses the installed Woord (`%LOCALAPPDATA%\Programs\Woord`). After a card that changes the app, `install.ps1` upgrades it; Woord has to be closed.

## Next

Of the cards that Martin approved on 2026-12-27 only DOC-003 is left; the rest is on the board. New on 2026-12-28, from Martin: MACRO-003 (a debugger in the macro window, with three
open questions for him).

**DOC-003**, screenshots in the README, asked by Martin: the chart is in. The picture waits for a document of Martin with an AI picture in it, at
`docs/images/ai-picture.docx` (not to be committed).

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
| CHART-002 | `ab7886a` | Three chat tools: a chart from the document, a chart from the merge data, changing a chart |
| IMG-001 | `8f60fe5` | A window with the description, Make, Again, Insert; button Image Model on the AI page |
| INST-001 | the commit "INST-001: Install and upgrade Woord with one script" | `install.ps1` instead of ClickOnce, chosen by Martin |
| XLS-002 | the commit "XLS-002: A save that fails halfway keeps the old file" | `SafeFile`: both windows, Export to PDF and the mail merge write beside the file and swap |
| APP-002 | the commit "APP-002: Autosave" | Both windows keep a copy of unsaved work, renewed every minute, and offer it after a crash |
| PDF-003 | the commit "PDF-003: Save As PDF makes a copy" | The Word window goes on with the document, says so when it has unsaved changes, and stays open on closing |
| DATA-001 | the commit "DATA-001: A Data page with named sources" | A list of sources for the mail merge, the charts and *As Table* |
| AI-005 | the commit "AI-005: Edits of the chat as tracked changes" | *Track Edits* on the AI page: every edit of the chat can be accepted or rejected |
| APP-001 | the commit "APP-001: An icon and a splash screen" | Icon C for now; the splash screen only when no other Woord is open |
| XLS-003 | the commit "XLS-003: Excel files as a source, and records as a workbook" | A sheet as source for the mail merge, charts and *As Table*; *As Workbook* on the Data page |
| IMG-002 | the commit "IMG-002: Photos from the web, with their credit line" | *Web Photo* on the Insert page, from Openverse |
| APP-003 | the commit "APP-003: Remove the button Reviewing Pane" | It did nothing |
| DATA-002 | the commit "DATA-002: Ask your data" | The chat writes a query for a database, the user runs it, and the answer becomes a table or chart |
| AI-003 | the commit "AI-003: A merge field of the chat keeps its format" | A field that the chat writes in bold is bold |
| AI-006 | the commit "AI-006: The chat leaves a protected document alone" | Its tools changed a document in which the user could not type |
| CHART-003 | the commit "CHART-003: Columns and bars start at 0" | They started just below the lowest value, so a small difference looked large |
| DATA-003 | the commit "DATA-003: An XAF application as data source" | Records of an entity by way of the Web API of XAF, with a login and a filter in OData |
| MACRO-004 | the commit "MACRO-004: Example that reads from an XAF application" | A tenth example in the macro guide, with a hidden password, and three rules |

`783c0b9` carries the PDF-001 message by mistake; the empty commit `2e63242` has the right text. `c18c39f` carries the MAIL-001
message by mistake; the commit after it has the right text.

## Still to do

- AI-004, a question for Martin: while merged data is showing, the chat reads the filled-in values of that one record. Is that wanted?
- AI images: Martin tried it with his Google key on 2026-12-27, in the build from before the last fixes, and it worked. Not tried: OpenAI, xAI, and
  what a real error of a provider looks like in the window.
- The fixes after the second Gemini review of IMG-001 were tested but read by no reviewer; they are listed in
  `docs/reviews/2026-12-27-img-001/round-2-implementation-decisions.md`.
- AI images, decided by Claude and open for a veto: see Filled in (Claude) in `docs/plans/2026-12-27-images-design.md`.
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
- Follow-ups on the board: PDF-002 (signature written through typed text), MAIL-002, AI-002.
- The safe save was not tried on a network share, a USB stick, OneDrive or a disk that is really full. About ten lines changed after its last
  review; see `docs/reviews/2026-12-27-xls-002/round-2-implementation-decisions.md`.
- Autosave, decided by Claude and open for a veto: a copy every minute, without a setting; workbooks as well; the window stands still while a
  large file is copied (0.3 s for 500 pages, up to 2 s for 50,000 rows). What changed after its last review is in
  `docs/reviews/2026-12-27-app-002/round-2-implementation-decisions.md`.
- Data page, decided by Claude and open for a veto: a source is a connection with its query, not a connection by itself; records are read only when a
  source is chosen, never at the start; the table goes after the paragraph of the cursor; at most 1,000 rows. The fixes after the last review (about
  40 lines) were read by no reviewer; see `docs/reviews/2026-12-28-data-001/round-2-implementation-decisions.md`.
- Tracked edits of the chat, decided by Claude and open for a veto: the switch is only about the chat itself, not the commands in the context menu, macros
  or *As Table*; the author is *Woord AI*; a change of formatting is never tracked; the view stays as it is, so removed text shows only with All Markup on
  the Review page; in a few places an empty line stays after Accept (D16). The fixes after the third review were read by no reviewer, but tried with
  315 random edits; see `docs/reviews/2026-12-28-ai-005/round-3-fixes-decisions.md`. Not tried with a real model.
- Excel, decided by Claude and open for a veto: *As Workbook* asks for a name and saves before it opens; percentages and amounts come in as plain numbers,
  so a letter shows 0.15 for 15%; the value of merged cells counts for every record below; one more DevExpress package, of the same licence. Text that
  looks like a number (all of a CSV) stays text in the workbook. The workbooks were not opened in Excel itself, and the fixes after the second review
  were read by no reviewer; see `docs/reviews/2026-12-28-xls-003/round-2-implementation-decisions.md`.
- For Martin: Openverse allows 10 searches a day without a key. A free key gives more, but asks for a name and an e-mail address. Claude proposes to go on without.
- Photos, decided by Claude and open for a veto: only photos that may be used commercially and changed; always a credit line; no tool for the chat, which only points
  to the button. Not tried: a CMYK photo. The fixes after the second review were read by no reviewer; see
  `docs/reviews/2026-12-28-img-002/round-2-implementation-decisions.md`.
- The button Reviewing Pane on the Review page is gone, because it did nothing (APP-003). Decided by Claude and open for a veto; the pane itself would be a new feature.
- Ask your data, decided by Claude and open for a veto: Woord asks once per database before names of tables and columns go to the provider; only databases, not CSV or
  Excel; one more package, the SQL parser of Microsoft; *Let the chat correct it* sends only errors about the query itself; no *Save as source*. Not tried with a real model;
  see `docs/reviews/2026-12-28-data-002/round-2-implementation-decisions.md`.
- An XAF application as source, decided by Claude and open for a veto: the filter box also takes all options of OData (`$select`, `$expand`), so there is no list of fields; dates and times as the
  application shows them; of a list only the number; `http` is allowed, with a note in the window; the chat has no part in it. Tried against the MainDemo of DevExpress (EF Core). Not tried: XPO, and
  a server that divides its answer into pages. The fixes after the blind round were read by no reviewer; see `docs/reviews/2026-12-28-data-003/round-3-blind-decisions.md`.
  Upgrade the installed copy before saving such a source: an older Woord takes the settings for damaged, starts without them and keeps them as `settings.json.damaged`.
- Columns, bars and areas now start at 0 (CHART-003), decided by Claude and open for a veto. Charts made before stay as they are until the chat changes them.
- A protected document (AI-006), decided by Claude and open for a veto: the chat changes nothing in it, not even in the parts that this user may edit or when it is
  protected for tracked changes only.
- For Martin: which icon? `docs/icons/sheet.png` shows A to D; C is in now. For another one: copy its svg over `Woord/Woord.svg` and make `Woord.ico` of
  it (16 to 256 pixels). The smaller windows, such as Data sources, still have the default icon of .NET.
- For Martin: may the two bugs of tracked changes (below) be reported to DevExpress?

## Good to know

- DevExpress 26.2.3: `Document.TrackChanges.TrackFormatting` cannot be set; it assigns its own old value (`DocumentTrackChangesOptions.cs:77`).
  `TrackingOf` in `DocumentTools.cs` goes around it through an internal member; tests in `DataTests` and `TrackedEditsTests` fail when an upgrade
  changes that.
- DevExpress 26.2.3, also for a user who types: with Track Changes on, Enter at the end of a list item is tracked as a change of the format of that item
  as well, and Reject then takes its bullet away.
- Tracked changes: `Delete` gives every paragraph it touches the style of the first one, and `InsertHtmlText` gives the paragraph it goes into the style of
  its last one. `PutBack` in `DocumentTools.cs` repairs that; a new kind of edit has to go through `Change` for it.
- A test that fails between `BeginUpdateCharacters` or `BeginUpdateHeader` and its End hangs: read the values, end, and then compare.
- Tables: fill one between `BeginUpdate` and `EndUpdate` of the table itself, or 100 rows take 8 seconds. `Tables.Create` right after another table makes
  one table of the two, and looks at no protection.

- A real XAF Web API to test against: the MainDemo in `C:\Users\Public\Documents\DevExpress Demos 26.2\Components\XAF`. Copy it with `Directory.Packages.props`, set `isSqlServerAccessible` to false
  in `Program.cs` for a database in memory, and start it with `--urls http://127.0.0.1:5088`. The users are Sam and John, without a password.
- A new kind of source: ask `MergeSource.IsDatabase` for what understands SQL, not `!IsFile`.
- Queries of the chat go through `MergeSource.AskAsync`, never through `QueryAsync`: a rollback does not stop `COMMIT; DROP TABLE x`.
- Charts: `OfficeCharts.Instance.ActivateWinFormsCharts()` has to run before an editor is created, or DevExpress drops the charts of a
  document without a word. `Form1` does it; a new way to start Woord has to do it too.
- Charts: a change to an existing chart is not in Undo and does not set `Modified`. `Edit` in `DocumentTools.Charts.cs` changes a copy and
  swaps it in; use that for every new kind of change.
- Saving: DevExpress empties a file before it writes it. Never call `SaveDocument(path)` or `ExportToPdf(path)` of a control on a file of the
  user; go through `Form1.Save`, `SheetForm.Save` or `SafeFile.Write`. `Save` throws, `SaveOrTell` shows the message.
- Excel window: the control raises `DocumentLoaded` some time after `LoadDocument`, and right after it the workbook counts as saved. Set `Modified`
  after that event, not after the call.
- A test that shows a window needs `Application.Run` around it. With only `Application.DoEvents` an `await` goes on in another thread, and
  DevExpress then crashes at random places. See `AutosaveTests.InWindow`.
- `McpTests` measures time; next to the other parts of the tests it can fail on its limit of 4 seconds. Run it alone.
- `%APPDATA%\Woord\settings.json` holds real keys of Martin (Claude and Google): never print it, overwrite it or test against it.
- DevExpress: `InsertDocumentContent` replaces the theme of the document, outside Undo. `Section.Page` gives the paper upright, also for a landscape
  page, and equal columns come back as if there were no margins: use `DocumentTools.TextSize`.
- LLMTornado: the message of an exception holds the headers of the request with the API key. Always go through `AiClient.Readable`. Google does not
  look at `ApiUrlFormat`; a test redirects it with `UrlResolver`.
- `Revisions.Get(range)` misses a revision that is wider than the range.
- A test that calls a tool between `BeginUpdateHeader` and `EndUpdateHeader` hangs.
- `Woord.Tests.exe --resave <from> <to>` opens and saves a file with the real `Form1`, in a process of its own.
- The tests can run in three parts at the same time after one build (`dotnet test --no-build --filter`): Chart, Macro, the rest.
  That takes half a minute. Use `FullyQualifiedName~`; `Name~` finds nothing.
- `docs/design.md` has the decisions (D1 to D20) as built.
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
