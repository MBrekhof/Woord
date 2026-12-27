### Findings

1. **ACCEPTED-RISK** — [Woord/Form1.cs](file:///C:/Projects/woord/Woord/Form1.cs#L16) & [Woord/Form1.cs](file:///C:/Projects/woord/Woord/Form1.cs#L110) — **VERIFIED**
   - **Input that goes wrong:** Opening a password-encrypted `.doc` (Word 97–2003 binary) document containing a chart in `Form1` and saving it drops the chart.
   - **Basis:** DevExpress 26.2 explicitly lists encrypted `.doc` files alongside `.odt` as unsupported for charts (`https://docs.devexpress.com/WindowsForms/403054`, *Limitations* #2: *"The Rich Text Editor does not support charts in OpenDocument Text (.odt) documents and encrypted DOC files."*). `OpenFilter` includes `*.doc`, and only `.odt` is currently noted under accepted limits.
   - **Fix:** Accept encrypted `.doc` alongside `.odt` as a DevExpress 26.2.3 limitation (charts are dropped on load by DevExpress, so Woord cannot preserve them on save without an external converter).

---

### Questions

#### 1. Findings from earlier rounds
None.

#### 2. Path creating `RichEditControl` or `RichEditDocumentServer` before/without `Form1()`
**No** in current `Woord` production code:
- [Woord/Program.cs](file:///C:/Projects/woord/Woord/Program.cs#L12-L28) starts either `SheetForm` (which only uses `SpreadsheetControl`) or `Form1`.
- `Form1`'s field initializers across [Form1.cs](file:///C:/Projects/woord/Woord/Form1.cs#L16-L23), [Form1.Ai.cs](file:///C:/Projects/woord/Woord/Form1.Ai.cs#L17-L23), [Form1.MailMerge.cs](file:///C:/Projects/woord/Woord/Form1.MailMerge.cs#L14-L16), [Form1.Macros.cs](file:///C:/Projects/woord/Woord/Form1.Macros.cs#L13-L17), and [Form1.Designer.cs](file:///C:/Projects/woord/Woord/Form1.Designer.cs#L8) do not instantiate `RichEditControl` or `RichEditDocumentServer`.
- `OfficeCharts.Instance.ActivateWinFormsCharts()` is the first line of `Form1()` ([Form1.cs](file:///C:/Projects/woord/Woord/Form1.cs#L28)), before `InitializeComponent()` creates `richEditControl` ([Form1.Designer.cs](file:///C:/Projects/woord/Woord/Form1.Designer.cs#L71)).
- **Note on design wording:** `Form1` is *not* the only place that creates a `RichEditControl` — [Woord/Ai/ChatPanel.cs](file:///C:/Projects/woord/Woord/Ai/ChatPanel.cs#L21) creates `conversation = new RichEditControl(...)`. However, `ChatPanel` is only instantiated in `Form1.ToggleChat()` ([Form1.Ai.cs](file:///C:/Projects/woord/Woord/Form1.Ai.cs#L125)), strictly after `Form1()`, and never loads Word documents.
- Every `RichEditDocumentServer` in `Woord` — [MergeOutput.cs](file:///C:/Projects/woord/Woord/MailMerge/MergeOutput.cs#L36), [MergeOutput.cs](file:///C:/Projects/woord/Woord/MailMerge/MergeOutput.cs#L48), and [PdfToDocumentConverter.cs](file:///C:/Projects/woord/Woord/Pdf/PdfToDocumentConverter.cs#L447) — is only called from `Form1` instance methods ([Form1.MailMerge.cs](file:///C:/Projects/woord/Woord/Form1.MailMerge.cs#L105), [Form1.MailMerge.cs](file:///C:/Projects/woord/Woord/Form1.MailMerge.cs#L122), [Form1.cs](file:///C:/Projects/woord/Woord/Form1.cs#L135)), so always after `Form1()`.
- All 7 assemblies documented by DevExpress for `ActivateWinFormsCharts()` (`DevExpress.Spreadsheet.v26.2.Core`, `DevExpress.XtraSpreadsheet.v26.2`, `DevExpress.Charts.v26.2.Core`, `DevExpress.XtraCharts.v26.2`, `DevExpress.DataVisualization.v26.2.Core`, `DevExpress.TreeMap.v26.2.Core`, `DevExpress.XtraTreeMap.v26.2`) are present in [Woord.deps.json](file:///C:/Projects/woord/Woord/bin/Debug/net10.0-windows/Woord.deps.json) via `DevExpress.Win.Design 26.2.3`.

#### 3. Paths where a chart is still lost or could error
- **Encrypted `.doc`:** drops charts on load (finding #1 above).
- **Mail merge ([Form1.MailMerge.cs](file:///C:/Projects/woord/Woord/Form1.MailMerge.cs#L88-L125), [MergeOutput.cs](file:///C:/Projects/woord/Woord/MailMerge/MergeOutput.cs#L33-L84)):** `MergeTemplate()` saves as `DocumentFormat.OpenXml`, `MergeOutput` loads/merges/saves `.docx` or exports `.pdf` on a `Task.Run` MTA thread after `Form1()` activated charts, and `Program.OpenWindow(path)` opens merged `.docx` files in a new `Form1` process. No verified defect; worker-thread interaction with a live shown `Form1` (repainting while merging) and 3D/floating charts remain untested assumptions (see Q5).
- **Record preview ([Form1.MailMerge.cs](file:///C:/Projects/woord/Woord/Form1.MailMerge.cs#L66-L79)):** `ShowRecord`/`RefreshRecord` only toggle `MergeOptions.ActiveRecord` and `ViewMergedData`, without reloading or re-serializing the document. No verified defect; untested with charts.
- **Recovery copy & going back to the old text ([Form1.Macros.cs](file:///C:/Projects/woord/Woord/Form1.Macros.cs#L110-L156), [Form1.Macros.cs](file:///C:/Projects/woord/Woord/Form1.Macros.cs#L178-L219), [RecoveryCopy.cs](file:///C:/Projects/woord/Woord/Macros/RecoveryCopy.cs#L24-L45)):** `before` is saved with `richEditControl.SaveDocument(DocumentFormat.OpenXml)`, written verbatim to `RecoveryCopy`, and loaded back with `richEditControl.LoadDocument(..., DocumentFormat.OpenXml)` inside `Form1` (either in-place on `DialogResult.No` or in a new `Form1` via `/recover`). Charts are preserved on all of these paths.
- **Macro run ([Macro.cs](file:///C:/Projects/woord/Woord/Macros/Macro.cs#L96-L114)):** runs on the UI thread in `Form1` after chart activation. A macro that replaces the document via `Document.Text`/`RtfText`/`HtmlText` triggers `result.Replaced == true` and offers rollback from `before` (`OpenXml`); an in-place macro leaves untouched charts alone.

#### 4. Are the two tests real?
- **`Opening_and_saving_keeps_a_chart`** ([ChartTests.cs](file:///C:/Projects/woord/Woord.Tests/ChartTests.cs#L55-L65), [McpTests.cs](file:///C:/Projects/woord/Woord.Tests/McpTests.cs#L28-L41)): **Yes.** The `--resave` child process runs `McpTests.cs`'s `Program.Main` and never initializes `ChartTests`, so `static ChartTests()` does not run there. Removing `ActivateWinFormsCharts()` from `Form1()` (or moving it after `InitializeComponent()`) causes `editor.LoadDocument(from)` in `--resave` to drop the chart and `Assert.Equal([14], Charts(saved))` to fail. Unhandled exceptions on the STA thread fail the process exit-code check with stderr.
- **`Every_merged_letter_gets_the_chart`** ([ChartTests.cs](file:///C:/Projects/woord/Woord.Tests/ChartTests.cs#L67-L84)): **Real for merge behaviour, not for Woord startup wiring.**
  - Because `static ChartTests()` calls `ActivateWinFormsCharts()`, this test would still pass if `Form1.cs`'s change were reverted (as noted in the design).
  - For `.docx` (`MergeOutput.OneFile`), it asserts two charts exist with one series each and `B3 == 14`, so dropping the chart, duplicating it only once, or losing its worksheet data fails the test.
  - For `.pdf` (`MergeOutput.FilePerRecord` on the xUnit MTA worker thread), `"Q2"` exists only in the chart's embedded worksheet (`sheet["A3"]`), so if the chart fails to render into `Bob.pdf` or throws on the worker thread, `Assert.Contains("Q2", read.Text)` fails. (It inspects `Bob.pdf` only, not `Anna.pdf`, and does not test `OneFile` to `.pdf`.)

#### 5. Assumptions the design depends on
1. **`Form1()` calling `ActivateWinFormsCharts()` before `InitializeComponent()` preserves charts on open/save of `.docx` in a fresh process:** proven by `ChartTests.Opening_and_saving_keeps_a_chart`.
2. **`MergeOutput.OneFile` (`.docx`) and `MergeOutput.FilePerRecord` (`.pdf`) keep/draw an inline 2D column chart on an MTA worker thread when charts are activated:** proven by `ChartTests.Every_merged_letter_gets_the_chart`.
3. **No `RichEditControl` or `RichEditDocumentServer` is created before `Form1()` in any production entry point:** none exists (verified by code inspection only; would break silently if a future headless/CLI or `SheetForm` path uses `RichEditDocumentServer` without calling `ActivateWinFormsCharts()` in `Program.Main` or a module initializer).
4. **Activating `ActivateWinFormsCharts()` on `Form1`'s STA UI thread and then exporting PDF with charts on a `Task.Run` MTA thread while a shown `Form1` is alive (and potentially repainting) does not error or race:** none exists (`Every_merged_letter_gets_the_chart` activates and runs on the same MTA thread with no `Form1`; `--resave` never shows `Form1` or exports PDF).
5. **Floating charts (`TextWrappingType != InLineWithText`), charts in headers/footers/text boxes, hierarchical charts (Treemap/Sunburst), and 3D charts survive open/save, mail merge, and worker-thread PDF export:** none exists (tests only use an inline 2D `ColumnClustered` chart).
6. **Interactive rendering in a shown `Form1` and `Form1.ExportToPdf()` work with charts:** none exists.
7. **Record preview (`ViewMergedData` / `ShowRecord` / `RefreshRecord`) preserves charts:** none exists.
8. **Macro snapshot/rollback (`Replaced == true` -> No), `RecoveryCopy` recovery, and `Undo()` after an in-place macro deletes/edits a chart preserve/restore charts:** none exists.
9. **Other supported Word formats in `OpenFilter` (unencrypted `.doc`, `.docm`, `.dotx`, `.dotm`, `.dot`, FlatOpc `.xml`) preserve charts:** none exists (only `.docx` is tested).

BLOCKING: 0, SHOULD-FIX: 0, ACCEPTED-RISK: 1
