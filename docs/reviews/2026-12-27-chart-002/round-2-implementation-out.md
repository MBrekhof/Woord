### 1. Findings of Round 1

| # | Round 1 finding | Status | Evidence & test audit |
|---|---|---|---|
| 2.1 | Merged record showing leaks via `read_document` / `read_selection` / `insert_text` | **OBSOLETE** (accepted / AI-004) | Unchanged by this diff; not made worse. |
| 2.2 | Cell-referenced chart title leaks a group name via `Describe` | **FIXED** | [WordChart.cs:53](file:///C:/Projects/woord/Woord/Ai/WordChart.cs#L53) checks `TextType: ChartTextType.Value` (skipping `Reference` and `Auto`); [DocumentTools.Charts.cs:63](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Charts.cs#L63) always calls `WordChart.SetTitle(shape, title)` even when `title == ""`. Test: `No_answer_holds_a_value_of_the_data` ([ChartToolsTests.cs:376-380](file:///C:/Projects/woord/Woord.Tests/ChartToolsTests.cs#L376-L380)) — real, sets `Title.SetReference(sheet["A2"])` and verifies both `read_document` and `read_selection` return `no title`. (Does not test `insert_data_chart(..., instead_of: ..., title: "")` clearing an existing reference, though line 63 always runs.) |
| 2.3 | Uncaught exceptions in `read_document` / `read_selection` leak `e.Message` | **FIXED** | [DocumentTools.Charts.cs:25-30](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Charts.cs#L25-L30) wraps `WordChart.Describe` in `try/catch` returning `"unreadable"`, used by both `ReadDocument` and `SelectedText`. **No test exists.** |
| 3.1 | `0.750`, `1.234`, `1,000` silently misparsed 1000× | **FIXED** in `FromRecords` (per Round 1 decision: `[1-9]` + two-way note) / **NOT FIXED** in `ReadLabel` / `MakeLabelsNumbers` | [ChartNumbers.cs:111-146](file:///C:/Projects/woord/Woord/Ai/ChartNumbers.cs#L111-L146) fixes `FromRecords`. Test: `Reads_a_column_one_way` ([ChartNumbersTests.cs:56-76](file:///C:/Projects/woord/Woord.Tests/ChartNumbersTests.cs#L56-L76)) — real, covers `0.750`, `1.234`, `1,000`, `1.200,50` in `nl-NL` and `en-US` and checks the doubt note. Does **not** test `ReadLabel` ([ChartNumbers.cs:149](file:///C:/Projects/woord/Woord/Ai/ChartNumbers.cs#L149)), which still misparses `"1.234"` / `"1,234"` without a note (see §2). |
| 3.2 | Scatter X values lost across culture mismatch in `Labels` | **FIXED** | [ChartNumbers.cs:20,36,104](file:///C:/Projects/woord/Woord/Ai/ChartNumbers.cs#L20), [WordChart.cs:84,135](file:///C:/Projects/woord/Woord/Ai/WordChart.cs#L84). Test: `Scatter_keeps_the_numbers_apart_from_how_they_are_written` ([ChartNumbersTests.cs:135-141](file:///C:/Projects/woord/Woord.Tests/ChartNumbersTests.cs#L135-L141)) — real, runs in `nl-NL`. |
| 3.3 | `DateTime` seconds, `decimal` scale, overflow, `bool` / mixed DB columns | **FIXED** | [ChartNumbers.cs:84,139-141,156,162](file:///C:/Projects/woord/Woord/Ai/ChartNumbers.cs#L139-L162). Tests: `Reads_what_a_database_gives` ([ChartNumbersTests.cs:86-94](file:///C:/Projects/woord/Woord.Tests/ChartNumbersTests.cs#L86-L94)) and `Puts_numbers_and_dates_in_order` ([ChartNumbersTests.cs:130-131](file:///C:/Projects/woord/Woord.Tests/ChartNumbersTests.cs#L130-L131)) — real, exercise `bool`, `NaN`, `Infinity`, `sum` overflow, `10m`/`10.00m`, and `DateTime` seconds. |
| 3.4 | Age groups (`1-5`) sorted as dates; untrimmed padding | **FIXED** | [ChartNumbers.cs:134,161,199](file:///C:/Projects/woord/Woord/Ai/ChartNumbers.cs#L161) requires `\b[0-9]{4}\b` and trims text. Tests: `Puts_numbers_and_dates_in_order` ([ChartNumbersTests.cs:128](file:///C:/Projects/woord/Woord.Tests/ChartNumbersTests.cs#L128)), `Reads_a_column_one_way` (`" 5 "`), `Calculates_per_group` (`" Utrecht "`) — real. |
| 4.1 | Bookmarks/comments shrunk, duplicated under Track Changes, or detached | **NOT FIXED** (bookmark-over-text-plus-chart accepted; Track Changes comment deletion bug introduced) | [DocumentTools.Charts.cs:175-179](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Charts.cs#L175-L179) strips comments/bookmarks from `other` whenever `TrackChanges.Enabled` is true, which **deletes** comments/bookmarks on a chart inserted by the current author under Track Changes (see §5). `Counts_the_charts_that_are_there` ([ChartToolsTests.cs:297-314](file:///C:/Projects/woord/Woord.Tests/ChartToolsTests.cs#L297-L314)) inserts charts *before* enabling Track Changes, so it misses that path; `A_comment_on_the_chart_stays` ([ChartToolsTests.cs:317-323](file:///C:/Projects/woord/Woord.Tests/ChartToolsTests.cs#L317-L323)) tests only a top-level comment with Track Changes OFF. |
| 4.2 | `InsertDocumentContent` by `Stream` inserts extra paragraph break | **FIXED** | [DocumentTools.Charts.cs:184](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Charts.cs#L184) uses `copy.Range` (`DocumentRange`). Tests: `In_a_table_and_next_to_a_field` ([ChartToolsTests.cs:270-285](file:///C:/Projects/woord/Woord.Tests/ChartToolsTests.cs#L270-L285)) and `A_floating_chart_stays_where_it_is` ([ChartToolsTests.cs:288-297](file:///C:/Projects/woord/Woord.Tests/ChartToolsTests.cs#L288-L297)) — real, verify text, paragraph count, table cell, and field count stay intact. |
| 4.3 | Linked Excel, Word 2013 styles, multi-sheet null `GetDataRange()`, `ChartEx`, groups/canvases | **OBSOLETE** (accepted: links, Word 2013 styles, groups/canvases) / **FIXED** for crash safety | Exceptions in `Describe` caught in `Marks` ([DocumentTools.Charts.cs:27](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Charts.cs#L27)); exceptions in chart tools caught in `Chart` ([DocumentTools.Charts.cs:102](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Charts.cs#L102)). No test for `ChartEx` or multi-sheet null `GetDataRange()`. |
| 4.4 | Unaccepted `InsertRevision` copied when Track Changes is OFF | **FIXED** | [DocumentTools.Charts.cs:174](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Charts.cs#L174) calls `other.Document.Revisions.AcceptAll()`. **No test exists** for Track Changes OFF with an existing unaccepted `InsertRevision`. |
| 5.1 | `LeaveOut` on formulas, unaligned/multi-X series, row-oriented charts, cell-referenced titles, hidden rows, `ValueFromCells` | **NOT FIXED** (hidden rows under `PlotVisibleOnly`, `ValueFromCells` / `ErrorBars`) / **FIXED** for formulas, alignment, row-oriented, cell-referenced title | [WordChart.cs:106-123,151](file:///C:/Projects/woord/Woord/Ai/WordChart.cs#L106-L123). Test: `Charts_laid_out_by_someone_else` ([ChartToolsTests.cs:198-235](file:///C:/Projects/woord/Woord.Tests/ChartToolsTests.cs#L198-L235)) — real for row-oriented table, formulas, unaligned ranges, and cell-referenced title; does not test hidden rows or `ValueFromCells`/`ErrorBars` (see §4). |
| 5.2 | `keep` on both axes, name collisions, duplicate labels | **FIXED** | [WordChart.cs:155-174](file:///C:/Projects/woord/Woord/Ai/WordChart.cs#L155-L174). Tests: `Changes_a_chart_in_one_step` (`keep` `"Q3\nQ1"`, `"2026"`) and `Two_things_with_one_name` ([ChartToolsTests.cs:189-195](file:///C:/Projects/woord/Woord.Tests/ChartToolsTests.cs#L189-L195)) — real, exercise all three cases. |
| 5.3 | Single-slice formatting shifts up | **OBSOLETE** (accepted) | — |
| 6.1 | Sharing more than `FindParagraph` breaks `InsertText` | **FIXED** | [DocumentTools.cs:94-103,164](file:///C:/Projects/woord/Woord/Ai/DocumentTools.cs#L94-L103) shares only `FindParagraph`; `InsertText`, `ReadDocument`, and `SelectedText` are unchanged for documents without charts. Test: [DocumentToolsTests.cs](file:///C:/Projects/woord/Woord.Tests/DocumentToolsTests.cs) — real, unchanged assertions. |
| 6.2 | Multi-column / cell width and `SelectedText()` chart markers | **FIXED** (cell width accepted) | [DocumentTools.Charts.cs:148-150](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Charts.cs#L148-L150) uses narrowest column; [DocumentTools.cs:62-63](file:///C:/Projects/woord/Woord/Ai/DocumentTools.cs#L62-L63) puts `Marks` inside `SelectedText()`. Tests: `Fits_the_text` ([ChartToolsTests.cs:256-267](file:///C:/Projects/woord/Woord.Tests/ChartToolsTests.cs#L256-L267)) and `A_floating_chart_stays_where_it_is` ([ChartToolsTests.cs:295-296](file:///C:/Projects/woord/Woord.Tests/ChartToolsTests.cs#L295-L296)) — real. |

---

### 2. `ChartNumbers.FromRecords` and its `Reader`

In `Numbers` ([ChartNumbers.cs:111-128](file:///C:/Projects/woord/Woord/Ai/ChartNumbers.cs#L111-L128)), the `[1-9]` leading-digit rule and the `new[] { point, comma }` doubt check catch every pure 3-digit `.` vs `,` ambiguity (`1.234`, `1,000`, `1.234` + `1,234`, `0` + `1.000`). The only mixed-locale column that passes without a note is one that is genuinely valid in the other locale (e.g. `["1,234", "2.5"]` is valid US English).

Two real defects remain:

- **[BLOCKING] `ChartNumbers.ReadLabel` / `WordChart.MakeLabelsNumbers` silently misparses thousands-grouped and mixed-culture labels when changing to a scatter chart, and runs after `ChangeKind(Scatter)`** — VERIFIED
  - **Where:** [ChartNumbers.cs:149](file:///C:/Projects/woord/Woord/Ai/ChartNumbers.cs#L149), [WordChart.cs:141-146](file:///C:/Projects/woord/Woord/Ai/WordChart.cs#L141-L146), [DocumentTools.Charts.cs:78-81](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Charts.cs#L78-L81), [ChangeChartTypeCommand.cs:204-215](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraSpreadsheet/DevExpress.Spreadsheet.Core/DocumentModel/Charts/Commands/ChangeChartTypeCommand.cs#L204-L215), [DataReference.cs:839-858](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraSpreadsheet/DevExpress.Spreadsheet.Core/DocumentModel/Charts/Data/DataReference.cs#L839-L858).
  - **Concrete input:**
    1. On `nl-NL` Windows, a column chart has text labels `["1.234", "2.500"]` (Dutch thousands) or `["1,234", "2,500"]` (US thousands). Calling `change_chart(chart: 1, type: "scatter")` runs `MakeLabelsNumbers` → `ChartNumbers.ReadLabel`, which creates `new Reader(decimalSep, null)` (no thousands separator) and falls back per cell to `Plain.Read`. Both `"1.234"` and `"1,234"` silently become **`1.234`** (1000× too small) with no doubt note and no refusal. Likewise, mixed labels `["10,5", "10.5"]` both parse to `10.5` because `ReadLabel` is evaluated cell by cell instead of one way for the whole column.
    2. In [DocumentTools.Charts.cs:78-81](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Charts.cs#L78-L81), `WordChart.ChangeKind(shape, ChartKind.Scatter)` runs *before* `WordChart.MakeLabelsNumbers(shape)`. `ChangeChartTypeCommand.ExecuteCore` calls `chart.UpdateDataReferences()` → `DetectScatterArguments()` while the cells are still text, leaving `Arguments.ValueType == String` (`isNumber = false`) on the chart model until a later refresh/reload; `A_scatter_gets_real_numbers_for_its_horizontal_axis` only checks `cell.Value.IsNumeric`, not the plotted X axis.
  - **Fix:** Parse the whole label range in `MakeLabelsNumbers` using the same one-way column logic as `Numbers` (propagating or refusing ambiguous/mixed labels), and run `MakeLabelsNumbers` *before* `ChangeKind(shape, ChartKind.Scatter)` so `ChangeChartTypeCommand`'s `UpdateDataReferences()` detects numeric scatter arguments immediately.

- **[SHOULD-FIX] Fallback reader order ignores Windows's decimal separator on non-`.` group-separator cultures, and `LabelsOf` only tries `windows`** — VERIFIED
  - **Where:** [ChartNumbers.cs:114-120](file:///C:/Projects/woord/Woord/Ai/ChartNumbers.cs#L114-L120), [ChartNumbers.cs:155,161](file:///C:/Projects/woord/Woord/Ai/ChartNumbers.cs#L155-L161).
  - **Concrete input:**
    1. On `fr-FR`, `pl-PL`, `sv-SE`, `fi-FI`, or `ru-RU` (`NumberDecimalSeparator = ","`, `NumberGroupSeparator = "\u202F"`/`"\u00A0"`), a European CSV column `["1.234", "2.500"]` fails `windows`; the loop `new[] { windows, point, comma }` tries `point` before `comma` and picks `[1.234, 2.5]` instead of `[1234, 2500]` (with the doubt note).
    2. In `LabelsOf`, `reader` is only `windows`: on `nl-NL`, an English 3-decimal group column `["1.234", "500"]` is parsed as `[1234, 500]` and sorted `500, 1.234` with no note, while `["10.5", "2.5"]` is not sorted numerically.
  - **Fix:** Order the fallback readers as `format.NumberDecimalSeparator == "," ? [windows, comma, point] : [windows, point, comma]`; in `LabelsOf`, determine numeric sort keys using the same one-way column reader rather than `windows` alone.

---

### 3. `ChartNumbers.FromTable`

- **[BLOCKING] `FromTable` silently shifts columns (plotting wrong values under the wrong series) when outer pipes are missing with empty edge cells, silently drops data rows of dashes as rulers, and mis-splits `\\|`** — VERIFIED
  - **Where:** [ChartNumbers.cs:27,45-51,198-200](file:///C:/Projects/woord/Woord/Ai/ChartNumbers.cs#L27-L51).
  - **Concrete inputs:**
    1. **Missing outer pipes + empty first/last cell:**
       ```
        | 2025 | 2026
       ---|---|---
       Q1 | 10 |
       ```
       or
       ```
        | 2025 | 2026
       ---|---|---
        | 10 | 14
       ```
       `Cells` calls `line.Trim()`, then strips leading `|` and trailing `|`. `" | 2025 | 2026"` loses its leading column separator and becomes `["2025", "2026"]` (2 cells; series `2025` is silently discarded as the top-left corner cell). `"Q1 | 10 | "` loses its trailing separator and becomes `["Q1", "10"]` (2 cells). Both rows have length 2, so `FromTable` succeeds and silently plots `2025`'s value `10` under series `2026` (and in the second table plots label `"10"` with value `14` under `2026`). Even when body rows are filled, `" | 2025 | 2026"` or a valid body row `"Q1 | 10 | "` is falsely rejected for wrong cell count.
    2. **Label of dashes with dash placeholders:** A plausible table row `| - | - |` or `| -- | - | - |` (unknown/empty group with `-` for missing values) matches `Ruler()` (`^:?-+:?$`) on every cell because `Where(r => !r.All(c => Ruler().IsMatch(c)))` runs on *all* rows, so the entire row is silently dropped instead of refusing `"-"`.
    3. **Escaped backslash before a real pipe:** `| C:\\| 10 |` (a cell ending in a literal backslash followed by a column separator): `Pipe()` (`(?<!\\)\|`) and `!line.EndsWith("\\|")` check only one preceding backslash instead of an odd number of backslashes, so the separator is not split and `.Replace("\\|", "|")` corrupts `\\|` into `\|`.
  - **Fix:** Only strip outer pipes when the line has *both* a leading and trailing unescaped pipe (or decide once per table from the header/ruler rather than per-line single-sided stripping); strip at most one ruler row at row index 1 (immediately after the header); match unescaped pipes with an even-backslash lookbehind `(?<!\\)(?:\\\\)*\|` and unescape `\\` alongside `\|`.

---

### 4. `WordChart.LeaveOut` and `Layout`

The removal order in [WordChart.cs:181-183](file:///C:/Projects/woord/Woord/Ai/WordChart.cs#L181-L183) (`chart.Series[i].Delete()` descending → `Remove(line, row: !layout.Down)` descending by sheet line → `Remove(first + i, row: layout.Down)` descending) is index-safe: series deletion runs before removing their columns/rows, distinct column/row removals run high-to-low, and removing columns (when `Down == true`) or rows (when `Down == false`) does not shift `first` on the orthogonal axis.

Two issues remain:

- **[BLOCKING] `Layout` / `LeaveOut` / `Read` ignore hidden rows/columns (`PlotVisibleOnly = true`) and `ValueFromCells` / `ErrorBars` references, and the post-check does not verify surviving values** — VERIFIED
  - **Where:** [WordChart.cs:106-136,148-188](file:///C:/Projects/woord/Woord/Ai/WordChart.cs#L106-L188), [DataReference.cs:370,461,875-890](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraSpreadsheet/DevExpress.Spreadsheet.Core/DocumentModel/Charts/Data/DataReference.cs#L875-L890).
  - **Concrete inputs:**
    1. A Word-authored chart (`chart.Options.PlotVisibleOnly == true` by default) has a hidden row `Q2` (`sheet.Rows[2].Visible = false`) with value `-5` while visible rows `Q1=10, Q3=20` are positive (or visible rows are `0` and hidden row `Q2` is `10`). `Layout.Of` passes and `Read` reads all cells ignoring `Visible`, so `Check(Pie)` wrongly refuses a positive pie or accepts an all-zero pie; `LeaveOut(leave_out: ["Q1"])` leaves hidden `Q2` in the workbook, and `LeaveOut(leave_out: ["Q2"])` silently removes an unplotted hidden row.
    2. A chart whose surviving series has `ErrorBars` or `CustomDataLabels` (`ValueFromCells`) pointing into a removed series column passes `Layout.Of` and `!HasFormula`; removing that column leaves `#REF!` in those labels/error bars, and the post-check ([WordChart.cs:186](file:///C:/Projects/woord/Woord/Ai/WordChart.cs#L186)) checks only `now.Labels` and `now.Series.Name` (not values or auxiliary ranges).
  - **Fix:** In `Layout.Of` (or `Read`/`LeaveOut`), refuse with `TooSpecial` if `chart.Options.PlotVisibleOnly` is true and any row/column intersecting `Labels` or `Values` has `!Visible`; in `LeaveOut`, refuse if any series has custom `ErrorBars` or `ValueFromCells` data labels, and assert surviving `now.Series[k].Values` match the expected values before committing.

- **[SHOULD-FIX] `LeaveOut` does not update `Legend.Visible` when reducing a chart to one series** — VERIFIED
  - **Where:** [DocumentTools.Charts.cs:78-80](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Charts.cs#L78-L80), [WordChart.cs:72,148-188](file:///C:/Projects/woord/Woord/Ai/WordChart.cs#L148-L188).
  - **Concrete input:** On a 2-series column chart (`2025`, `2026`), calling `change_chart(chart: 1, type: "line", leave_out: "2025")` runs `ChangeKind(Line)` while `Series.Count == 2` (`Legend.Visible = true`), then `LeaveOut` reduces it to 1 series without re-running `ShowLegend`, leaving a single-series legend visible (same when calling `leave_out: "2025"` without `type`).
  - **Fix:** Call `ShowLegend(chart, kind)` at the end of `LeaveOut` when `KindOf(shape)` is non-null.

---

### 5. `DocumentTools.Insert` and `Edit`

Positions stay right in a table cell and inline immediately before/after a field (`InsertDocumentContent(at + 1, copy.Range)` avoids `CopyLastParagraph`, and inserting before deleting prevents `DeleteContentOperation.cs:206` from deleting an enclosing single-item field). However, exception handling in `Insert` and Track Changes comment/bookmark handling in `Edit` have blocking bugs:

- **[BLOCKING] `DocumentTools.Insert` can leave partial paragraph-formatting changes behind or call `editor.Undo()` on the user's own previous edit** — VERIFIED
  - **Where:** [DocumentTools.Charts.cs:122-156](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Charts.cs#L122-L156).
  - **Concrete inputs:**
    1. Caret is in an empty heading (`# `), empty list item (`- `), or empty paragraph with `LineSpacingType = Exactly` (`paragraph.Range.Length == 1`), and `document.Shapes.InsertChart(...)` throws before line 142: lines 133-139 already mutated the paragraph (removed numbering, reset style/outline level and line spacing), while `changed` is still `false`, so `editor.Undo()` is skipped and the mutated paragraph stays while `Chart(...)` reports `"The document has not changed."`
    2. Caret is in an already-plain empty paragraph (`paragraph.Range.Length == 1`; lines 133-139 record no Undo change) and `InsertChart` returns `null` (0 history items pushed): line 142 sets `changed = true`, line 143 (`shape.TextWrapping = ...`) throws `NullReferenceException`, `document.EndUpdate()` commits an empty transaction, and `catch` calls `editor.Undo()` — **undoing the user's own previous edit**.
    3. Even when `InsertChart` succeeds and `WordChart.Fill` / `SetTitle` later throws, `editor.Undo()` leaves the broken placeholder chart on the Redo stack (`CanRedo == true`).
  - **Fix:** Build, fill, title, and size the new chart inside a temporary `RichEditDocumentServer` (as `Edit` already does), then insert `copy.Range` into `editor.Document` in one `Change(...)` block—eliminating `changed` and `editor.Undo()` on error completely.

- **[BLOCKING] `DocumentTools.Edit` deletes comments and bookmarks on a chart inserted by the current author while Track Changes is ON** — VERIFIED
  - **Where:** [DocumentTools.Charts.cs:175-179,185](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Charts.cs#L175-L179), [DeleteContentOperation.cs:254-268](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentModel/DeleteContentOperation.cs#L254-L268).
  - **Concrete input:** User turns Track Changes ON, inserts a chart (manually or via chat, so `run.IsInsertedBy(currentAuthor)` is `true`), attaches a comment or bookmark to the chart, and edits it via `change_chart` or `insert_data_chart(instead_of: ...)`. `Edit` strips all comments and bookmarks from `other` solely because `document.TrackChanges.Enabled` is `true`, assuming the old chart remains. Then `document.Delete(range(at, 1))` physically deletes the current author's inserted run, and `DeleteContentOperation.CanDeleteBookmark` returns `true` and deletes the original comment/bookmark as well—permanently losing them. (Also, with Track Changes OFF, a reply comment anchored strictly to the chart whose `ParentComment` covers a wider range is still detached to `ParentComment = null` per `CopySectionOperation.cs:1728`.)
  - **Fix:** Only strip comments/bookmarks from `other` when `old` will actually survive as a deletion revision (i.e. `document.TrackChanges.Enabled` and `document.Revisions.Get(old)` has no `RevisionType.Inserted` by the current author).

---

### 6. Can any answer or exception text still hold a value of the records?

No new leak found across all 9 tools, `SelectedText()`, and argument binding:
- **Chart tools (`insert_chart`, `insert_data_chart`, `change_chart`):** All wrapped in `Chart(...)` ([DocumentTools.Charts.cs:98-103](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Charts.cs#L98-L103)). Every `ChartException` and `report` contains only counts, column names, or model-supplied strings; any other exception returns only `e.GetType().Name`.
- **Argument binding (`AIFunctionFactory.Create` + `IncludeDetailedErrors = true` in [ChatPanel.cs:36](file:///C:/Projects/woord/Woord/Ai/ChatPanel.cs#L36)):** Runs before the method body and only sees JSON arguments sent by the model, never `records` rows.
- **`read_document`, `read_selection`, `SelectedText`:** `Marks` ([DocumentTools.Charts.cs:25-30](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Charts.cs#L25-L30)) catches any exception from `WordChart.Describe` and emits `"unreadable"`; `WordChart.Describe` only reads `Title.PlainText` when `Visible && TextType == ChartTextType.Value` (skipping `Reference` and `Auto`); `InsertDataChart` with `instead_of > 0` always calls `SetTitle(shape, title)` even when `title == ""`.
- **`list_merge_fields` / `MergeFields()`:** Returns `DataColumn.ColumnName` only (and `MergeSource` assigns `"Column1"` etc. when `HasHeader == false`).
- *(Merged record showing in `MERGEFIELD` via `read_document`/`read_selection` is accepted under AI-004.)*

---

### 7. Assumptions the design depends on

| # | Assumption | Proving test |
|---|---|---|
| 1 | `ChangeKind(Scatter)` + `MakeLabelsNumbers` makes DevExpress actually plot numeric X coordinates (not `1, 2`) | **None exists** (`A_scatter_gets_real_numbers_for_its_horizontal_axis` at [ChartToolsTests.cs:99-106](file:///C:/Projects/woord/Woord.Tests/ChartToolsTests.cs#L99-L106) checks only `cell.Value.IsNumeric`, not `Arguments` value type or rendered/saved XML; see §2). |
| 2 | `Read`, `Fill`, `ChangeKind`, save/reload, and PDF export work for all 7 chart types | `Every_type_can_be_made_saved_and_changed` ([ChartToolsTests.cs:84-97](file:///C:/Projects/woord/Woord.Tests/ChartToolsTests.cs#L84-L97)). |
| 3 | `LeaveOut` physically removes excluded labels/series from the embedded `.xlsx` inside `.docx` | `What_is_left_out_is_not_in_the_file_either` ([ChartToolsTests.cs:156-169](file:///C:/Projects/woord/Woord.Tests/ChartToolsTests.cs#L156-L169)). |
| 4 | `LeaveOut` works on row-oriented charts with Excel tables and refuses formulas/unaligned ranges/cell-referenced titles | `Charts_laid_out_by_someone_else` ([ChartToolsTests.cs:198-235](file:///C:/Projects/woord/Woord.Tests/ChartToolsTests.cs#L198-L235)). **None exists** for hidden rows (`PlotVisibleOnly`), `ValueFromCells` data labels, or `ErrorBars`. |
| 5 | `Insert` / `Edit` are 1 Undo step, Redo restores chart, `Modified` becomes true | `Inserts_a_chart_from_a_table`, `Changes_a_chart_in_one_step` ([ChartToolsTests.cs:40-49,68,131](file:///C:/Projects/woord/Woord.Tests/ChartToolsTests.cs#L40-L49)). |
| 6 | Failed `Insert` rolls back cleanly without altering prior user edits or formatting | **None exists** (broken; see §5). |
| 7 | `Edit` preserves table cell, adjacent field, floating position/offset, and comments/bookmarks | `In_a_table_and_next_to_a_field`, `A_floating_chart_stays_where_it_is`, `Counts_the_charts_that_are_there`, `A_comment_on_the_chart_stays`. **None exists** for comments/bookmarks on a chart inserted while Track Changes is ON (broken; see §5), for `Revisions.AcceptAll()` with Track Changes OFF, or for `MovedFrom` revisions. |
| 8 | `Marks` catches DevExpress exceptions on unreadable/exotic charts (`ChartEx`, multi-sheet null `GetDataRange`) and `Chart(...)` hides non-`ChartException` messages | **None exists.** |
| 9 | `insert_data_chart(..., instead_of: n, title: "")` clears a pre-existing cell-referenced title | **None exists** (`No_answer_holds_a_value_of_the_data` sets `Title.SetReference` *after* `insert_data_chart` and only tests `Describe`). |
| 10 | `< ` space-insertion neutralizes DevExpress chart-title markup without altering `<5` | `A_title_is_text_and_not_markup` ([ChartToolsTests.cs:333-342](file:///C:/Projects/woord/Woord.Tests/ChartToolsTests.cs#L333-L342)). |
| 11 | Chart paragraph resets heading, list numbering, and `Exactly` line spacing; chart width clamps to narrow page/columns | `Goes_where_it_is_asked` ([ChartToolsTests.cs:239-253](file:///C:/Projects/woord/Woord.Tests/ChartToolsTests.cs#L239-L253)), `Fits_the_text` ([ChartToolsTests.cs:256-267](file:///C:/Projects/woord/Woord.Tests/ChartToolsTests.cs#L256-L267)). |
| 12 | All 9 tool schemas have single-type (non-nullable) parameters for Google/Gemini | `Every_parameter_has_one_type` ([DocumentToolsTests.cs:342-343](file:///C:/Projects/woord/Woord.Tests/DocumentToolsTests.cs#L342-L343)). |
| 13 | Selecting only a chart makes `ChatPanel` inform the model via `SelectedText().Length > 0` | `A_floating_chart_stays_where_it_is` ([ChartToolsTests.cs:295-296](file:///C:/Projects/woord/Woord.Tests/ChartToolsTests.cs#L295-L296)) tests `read_selection` (which delegates to `SelectedText()`); **none exists** for an inline chart selection alone or `ChatPanel` integration. |
| 14 | Caret in a header/footer/text box is refused by `Insert` | **None exists** (`Goes_where_it_is_asked` at [ChartToolsTests.cs:262-265](file:///C:/Projects/woord/Woord.Tests/ChartToolsTests.cs#L262-L265) adds header text and calls `Read(call)`, but never moves `CaretPosition` into the header and never calls `insert_chart` there!). |

BLOCKING: 5, SHOULD-FIX: 2, ACCEPTED-RISK: 0
