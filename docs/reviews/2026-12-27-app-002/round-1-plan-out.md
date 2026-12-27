### 1. Earlier round

None.

---

### 2. Every way `Modified` becomes `false` or a document is replaced

Walkthrough across Word (`Form1`) and Excel (`SheetForm`):

- **Save / Save As**: Word (`Form1.SaveTo`) sets `Modified = false` -> `ModifiedChanged` removes the copy immediately (Save As PDF in Word is accepted per PDF-003). Excel (`SheetForm.Save`) sets `sheet.Modified = false` only when `IsSheet(path)` (`Workbook.cs:264-274` clears both `History.Modified` and `innerModified` via `ChangeInnerModified(false)`, raising `ModifiedChanged`); Save As PDF/CSV leaves `Modified == true`, so the copy stays.
- **New**: Word raises `ModifiedChanged` and `EmptyDocumentCreated` -> copy removed. Excel (`Workbook.cs:2892-2894`) resets `innerModified = false` and swaps `History` **without** raising `ModifiedChanged` or `ContentChanged` — see **F9**.
- **Open**: Word `LoadDocument` sets `Modified = false` -> copy removed (opening an Excel file spawns a new window, keeping the Word doc and its copy). Excel `ShowOpenDialog` opens in a new window whenever `sheet.Modified || !string.IsNullOrEmpty(CurrentFileName)`, keeping the current workbook and its copy.
- **PDF conversion (`Form1.OpenPdf`)**: Old doc stays open and modified during conversion (old copy kept in case of cancel); `LoadDocument(result.Docx)` clears `Modified` (removes old copy), then synchronously sets `Modified = true` (marks dirty so the converted PDF is autosaved). `ExportToPdf` leaves `Modified` alone -> copy stays.
- **Mail merge browsing (`Form1.MailMerge.cs:62-77`)**: `ShowRecord` saves and synchronously restores `richEditControl.Modified`; an already-modified doc keeps its copy, an unmodified doc stays unmodified.
- **Undo**: Undoing back to the saved/empty state sets `History.Modified = false` and raises `ModifiedChanged` -> copy removed. On a recovered document or converted PDF, setting `Modified = true` sets `unmodifiedIndex = ForceModifiedIndex` (`DocumentHistory.cs:84`), so making an edit and undoing it keeps `Modified == true` and keeps the copy.
- **Macro**: Replacing the document (`Document.Text = ...`, `CreateNewDocument`, `LoadDocument`) clears history and raises `ModifiedChanged` with `Modified == false` mid-macro — see **F2**.
- **Chat tools (`DocumentTools*.cs`)**: All edits run synchronously on the UI thread inside `BeginUpdate`/`EndUpdate`, raise `ContentChanged`/`ModifiedChanged` (`Modified = true`), and never clear `Modified` or replace the document.
- **Closing, Windows shutting down, `Application.Exit` after an unhandled exception**: Normal `UserClosing` passes through `ConfirmClose` before `FormClosed`. Forced Windows shutdown (`WM_ENDSESSION`) and `Application.Exit()` after an unhandled exception can reach `FormClosed` without the user choosing to discard unsaved work — see **F1**.

#### Findings (Question 2)

- **F1 — BLOCKING — `FormClosed` deletes the autosave copy on Windows shutdown and after an unhandled-exception exit even when changes were not discarded**
  - **Where**: [2026-12-27-autosave.md](file:///C:/Projects/Woord/docs/plans/2026-12-27-autosave.md#L40), [Form1.cs](file:///C:/Projects/Woord/Woord/Form1.cs#L279-L286), [SheetForm.cs](file:///C:/Projects/Woord/Woord/SheetForm.cs#L163-L167), [Program.cs](file:///C:/Projects/Woord/Woord/Program.cs#L18-L21)
  - **Concrete input**:
    1. User has unsaved edits (`Modified == true`) in Word or Excel and initiates Windows shutdown/restart (`WM_QUERYENDSESSION`). `OnFormClosing` cancels (user clicks Cancel in `ConfirmClose`, or `macroRunning == true`, or Excel `FinishTyping()` returns `false` on a half-typed formula). User clicks "Shut down anyway" (or Windows forces restart), sending `WM_ENDSESSION` (`wParam != 0`). WinForms invokes `OnFormClosed(CloseReason.WindowsShutDown)` even though `OnFormClosing` cancelled, and `FormClosed` deletes the autosave copy.
    2. An unhandled UI-thread exception shows WinForms' default `ThreadExceptionDialog` (no `Application.ThreadException` handler in `Program.cs`). User clicks **Quit** -> `Application.Exit()` calls `OnFormClosing(CloseReason.ApplicationExitCall)` -> `ConfirmClose()`. If `SaveOrTell()` fails because the editor is in a broken state, the only way to exit is clicking No, and `FormClosed` deletes the recovery copy.
  - **Fix**: In `FormClosed`, only delete the copy when `!Modified` or when `ConfirmClose()` explicitly returned `true` during `CloseReason.UserClosing`. For `CloseReason.WindowsShutDown`, `CloseReason.TaskManagerClosing`, or `CloseReason.ApplicationExitCall` while still `Modified`, call `Release()` instead so the copy stays for the next start.
  - **Status**: ASSUMPTION (WinForms BCL `Form.WmEndSession` / `ThreadExceptionDialog` dispatch is not read from BCL source in this workspace; Woord's handlers in [Form1.cs](file:///C:/Projects/Woord/Woord/Form1.cs#L279-L286), [SheetForm.cs](file:///C:/Projects/Woord/Woord/SheetForm.cs#L163-L167), and [Program.cs](file:///C:/Projects/Woord/Woord/Program.cs#L18-L21) are VERIFIED).

- **F9 — SHOULD-FIX — Excel `New` does not raise `ModifiedChanged` or `ContentChanged`, so `Changed()` is never called**
  - **Where**: [2026-12-27-autosave.md](file:///C:/Projects/Woord/docs/plans/2026-12-27-autosave.md#L10-L11), [2026-12-27-autosave.md](file:///C:/Projects/Woord/docs/plans/2026-12-27-autosave.md#L35-L36), [2026-12-27-autosave.md](file:///C:/Projects/Woord/docs/plans/2026-12-27-autosave.md#L84), [SheetForm.cs](file:///C:/Projects/Woord/Woord/Sheets/SheetForm.cs#L57-L59); DevExpress [Workbook.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraSpreadsheet/DevExpress.Spreadsheet.Core/DocumentModel/Workbook/Workbook.cs#L2892-L2895)
  - **Concrete input**: User edits a workbook, autosave writes a copy, then user clicks **New** and answers No to `ConfirmClose`. `Workbook` resets `innerModified = false` and replaces `History` without raising `ModifiedChanged` or `ContentChanged`. If `SheetForm` only wires `ModifiedChanged`/`ContentChanged` to `Changed()`, the discarded workbook's copy stays on disk for up to a minute (failing the plan's own test `"New removes the copy"` and risking a bogus recovery prompt on kill).
  - **Fix**: In `SheetForm`, also call `autosave.Changed()` from `sheet.EmptyDocumentCreated` and `sheet.DocumentLoaded`.
  - **Status**: VERIFIED.

---

### 3. Timer firing while messages are pumped & what export touches in the open model

What the exports touch in DevExpress 26.2.3:
- **Word (`InnerRichEditDocumentServer.SaveDocumentCore`)**: Skips `DocumentModel.OnSave(isSaveAs)` (`InnerRichEditDocumentServer.cs:3658-3672`), so `DocumentProperties` (`Revision`, `Modified`, `LastModifiedBy`) are untouched. `ExportHelper.Export` calls `DocumentModel.PreprocessContentBeforeExport` (`DocumentModel.cs:2786-2793` -> `PieceTable.cs:5463-5465`), which only strips fields marked `DeferredDeleteFieldCode` (set only during `FinalMerging`/`InnerMasterDetailMerging`, `UpdateFieldOperation.cs:301-311`), not normal fields. `ContentControlVisitor.cs:185-194` temporarily calls `History.DisableHistory()`/`EnableHistory()` in `try/finally` without altering undo items. Selection and clipboard are untouched. `BeforeExport`, `AfterExport`, and `DocumentSourceChanged` are raised (`InternalAPI.cs:1410-1417`), none subscribed in `Form1`.
- **Excel (`sheet.SaveDocument(stream, format)`)**: Goes through `InternalAPI.ProcessBeforeExport` (`InternalAPI.cs:97-100`), `Workbook.OnBeforeExport` (`Workbook.cs:2466-2472`), `InnerSpreadsheetControl.OnBeforeExport` (`InnerSpreadsheetControl.cs:1221-1254`), `OpenXmlExporter.ExportCore` (`OpenXmlExporter.cs:846-861`), and `InnerSpreadsheetDocumentServer.SaveDocumentCore` (`InnerSpreadsheetDocumentServer.cs:583-586`). This mutates core properties, recalculates manual-mode workbooks, closes a Data Validation list editor that `IsAnyInplaceEditorActive` misses, flashes a `"Saving"` progress bar in the status bar, and raises `BeforeExport`/`DocumentPropertiesChanged`/`DocumentSaved`. (Typing in `SpreadsheetFormulaBar` does activate `InplaceEditor` via `FormulaBarController.cs:161-165`, so `IsInplaceEditorActive` covers the formula bar.)
- **Chat tools / Merge / `RunBusy`**: Synchronous chat edits run inside a single UI callback without pumping messages; modal dialogs (`ImageForm.Ask`, `ApprovalForm.Ask`) run outside `BeginUpdate`. `MergeToOneFile`/`MergeToFiles` operate on a separate `RichEditDocumentServer` on a worker thread. `OpenPdf` keeps the old document intact during `RunBusy` until `LoadDocument(result.Docx)` runs synchronously, though `Form1.Shown`'s `async void OpenFile` races `Offer` (see **F11**).

#### Findings (Question 3)

- **F3 — BLOCKING — `InnerControl.IsAnyInplaceEditorActive` misses `IsDataValidationInplaceEditorActive`, so autosave commits and closes open data-validation lists**
  - **Where**: [2026-12-27-autosave.md](file:///C:/Projects/Woord/docs/plans/2026-12-27-autosave.md#L16-L17), [2026-12-27-autosave.md](file:///C:/Projects/Woord/docs/plans/2026-12-27-autosave.md#L57-L58); DevExpress [InplaceEditor.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraSpreadsheet/DevExpress.Spreadsheet.Core/InnerSpreadsheetControl/InplaceEditor.cs#L55), [DataValidationInplaceEditor.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraSpreadsheet/DevExpress.Spreadsheet.Core/InnerSpreadsheetControl/DataValidationInplaceEditor.cs#L47), [InnerSpreadsheetControl.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraSpreadsheet/DevExpress.Spreadsheet.Core/InnerSpreadsheetControl/InnerSpreadsheetControl.cs#L1221-L1254)
  - **Concrete input**: User opens a Data Validation dropdown list on a cell in a modified workbook and pauses while choosing. `InnerControl.IsAnyInplaceEditorActive` is `IsInplaceEditorActive || IsCommentInplaceEditorActive` (`false`), contrary to the plan's claim that it covers "a cell, comment or list". The timer runs `sheet.SaveDocument(stream, format)` -> `OnBeforeExport` -> `DeactivateEditors(true)` -> `CommitAndCloseDataValidationInplaceEditor()`, closing the list and committing the highlighted item into the cell (and adding an Undo entry).
  - **Fix**: Check `inner.IsAnyInplaceEditorActive || inner.IsDataValidationInplaceEditorActive` (and/or bypass `ProcessBeforeExport` as in **F4**).
  - **Status**: VERIFIED.

- **F4 — SHOULD-FIX — Excel `sheet.SaveDocument(stream, format)` recalculates Manual-mode workbooks, mutates `DocumentCoreProperties`, and flashes a `"Saving"` progress bar in the status bar**
  - **Where**: [2026-12-27-autosave.md](file:///C:/Projects/Woord/docs/plans/2026-12-27-autosave.md#L12-L17), [2026-12-27-autosave.md](file:///C:/Projects/Woord/docs/plans/2026-12-27-autosave.md#L57-L60), [SheetForm.cs](file:///C:/Projects/Woord/Woord/Sheets/SheetForm.cs#L34); DevExpress [InternalAPI.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraSpreadsheet/DevExpress.Spreadsheet.Core/DocumentModel/InternalAPI.cs#L97-L100), [Workbook.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraSpreadsheet/DevExpress.Spreadsheet.Core/DocumentModel/Workbook/Workbook.cs#L2466-L2472), [DocumentCoreProperties.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraSpreadsheet/DevExpress.Spreadsheet.Core/DocumentModel/Workbook/DocumentCoreProperties.cs#L301-L305), [OpenXmlExporter.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraSpreadsheet/DevExpress.Spreadsheet.Core/DocumentFormats/OpenXml/Export/OpenXmlExporter.cs#L846-L861), [StatusBar.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraSpreadsheet/DevExpress.XtraSpreadsheet/PredefinedItems/StatusBar.cs#L165-L215), [InnerSpreadsheetDocumentServer.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraSpreadsheet/DevExpress.Spreadsheet.Core/InnerSpreadsheetControl/InnerSpreadsheetDocumentServer.cs#L583-L586)
  - **Concrete input**:
    1. A modified workbook set to Manual calculation with `RecalculateBeforeSaving == true` (Excel's default for Manual mode) and dirty/volatile formulas (`RAND()`, `NOW()`, or heavy formulas): every minute `OnBeforeExport` runs `CalculationChain.CalculateWorkbookIfHasMarkedCells()`, silently recalculating the open workbook and changing cell values.
    2. Any modified workbook: `ProcessBeforeExport` calls `DocumentCoreProperties.RegisterDocumentModification()`, overwriting `LastModifiedBy` and `Modified` (and `CheckAppVersion()`) on the open workbook — the same mutation the plan avoided in Word with `SaveDocumentCore`.
    3. Any modified workbook: `OpenXmlExporter.ExportCore` invokes `ProgressIndication.Begin("Saving", 0, 100, 0)`, which drives `ProgressBarItem` in `SheetForm`'s status bar to display a `"Saving"` progress bar and call `Control.UpdateCommandUI()` every minute, making the user think the workbook was saved.
  - **Fix**: Export via `new OpenXmlExporter(model, options).Export(stream)` / `new XlsmExporter(model, options).Export(stream)` directly (bypassing `ProcessBeforeExport`, `OnBeforeExport`, `DeactivateEditors`, `RegisterDocumentModification`, and `RaiseDocumentSaved`), and set `options.ClipboardMode = true` (which in `OpenXmlExporter.cs:846,860,865` only suppresses `ProgressIndication`) or temporarily suppress `IProgressIndicationService`.
  - **Status**: VERIFIED.

- **F11 — SHOULD-FIX — Timer can run during mouse drag, `IsUpdateLocked`, or startup `Offer`; `Form1.Shown`'s `async void OpenFile` races `Offer`; Word must not clear `dirty` on a failed export**
  - **Where**: [Form1.cs](file:///C:/Projects/Woord/Woord/Form1.cs#L79-L85), [Form1.cs](file:///C:/Projects/Woord/Woord/Form1.cs#L102-L126), [2026-12-27-autosave.md](file:///C:/Projects/Woord/docs/plans/2026-12-27-autosave.md#L31-L44)
  - **Concrete input**:
    1. Starting `Woord.exe scan.pdf` with an abandoned copy: `OpenFile` (`async void`) yields at `await File.ReadAllBytesAsync` inside `RunBusy` (`ribbonControl.Enabled = richEditControl.Enabled = false`), then `Offer` opens a modal dialog; `OpenPdf` can complete (or open `AskPassword` on top of `Offer`) while `Offer` is running, and if the timer is already started it can tick during `Offer`.
    2. User is dragging (selection, shape/picture, fill handle, column resize, or OLE `DoDragDrop`) when `WM_TIMER` fires, stalling mid-drag for up to 1.7–2.2 s.
    3. If Word clears its "changed since last copy" flag before export succeeds, a failed export is not retried the next minute.
  - **Fix**: Start the autosave timer only after `Offer` finishes; in `Form1.Shown`, `await` PDF opening (or run `Offer` before/after `OpenFile` completes); skip a timer tick when `Control.MouseButtons != MouseButtons.None` or the control/model `IsUpdateLocked`; clear `dirty` only after the new copy succeeds.
  - **Status**: VERIFIED.

- **AR1 — ACCEPTED-RISK — Word IME composition text is saved as-is if autosave ticks mid-composition**
  - **Where**: DevExpress [Ime.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.XtraRichEdit/PlatformAbstractionLayer/WindowsForms/Ime.cs#L163-L191), [Ime.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.XtraRichEdit/PlatformAbstractionLayer/WindowsForms/Ime.cs#L397-L426)
  - **Concrete input**: User is composing CJK text with an IME (`WM_IME_COMPOSITION`) when the 1-minute timer fires. `ImeController` inserts uncommitted `GCS_COMPSTR` directly into `DocumentModel` and only closes IME on `LostFocus`, mouse click, or command execution. `SaveDocumentCore` does none of those, so IME is not disturbed; the copy simply contains the uncommitted composition characters if Woord crashes at that instant.
  - **Fix**: None needed (or optionally check `richEditControl.GetService<IImeService>()?.IsActive == true` to skip the tick).
  - **Status**: VERIFIED.

---

### 4. `Pause`, `Resume`, `Keep`, and `Release` around `Form1.RunMacro`

Every exit of [Form1.Macros.cs](file:///C:/Projects/Woord/Woord/Form1.Macros.cs#L82-L159):
- **Early returns (`macroRunning`, `richEditControl.IsDisposed`, `busy != null`)**: Before `Pause`/`Keep`; autosave untouched.
- **Compile errors (`run == null`) or compile exception**: `Keep` not called; `Resume()` must still run if `Pause()` happened before `Compile`.
- **`Keep` throws (e.g. disk full)**: Macro does not run; `Keep` must leave any pre-existing autosave copy untouched until creating the new copy succeeds, and `Resume()` must run.
- **Freeze (infinite loop) -> process killed**: `Keep` wrote and holds the pre-macro copy; OS releases the lock on kill -> pre-macro document is offered at next start (provided `Changed()` did not delete it mid-macro — see **F2**).
- **Broken editor (`result?.Broken == true`, including `Editor.Dispose()`)**: `Release()` drops the handle, leaves the pre-macro copy on disk, and stops `Autosave` permanently so subsequent `FormClosed` (when the user closes the broken window as instructed) does not delete the released copy.
- **Disposed window (`Form1.Dispose()` called by macro)**: `Disposed` without `FormClosed` calls `Release()` (and `if (IsDisposed)` exits without calling `Resume()`), leaving the pre-macro copy on disk.
- **Normal exit / macro exception / replaced document (`Yes` or `No`)**: Exposed to three bugs in **F2** and VBA loss in **F6**.

#### Findings (Question 4)

- **F2 — BLOCKING — `Pause`/`Resume` interacts unsafely with `Changed()` on document replacement, post-macro dirty tracking, unmodified macros, and `finally` exits**
  - **Where**: [2026-12-27-autosave.md](file:///C:/Projects/Woord/docs/plans/2026-12-27-autosave.md#L35-L39), [2026-12-27-autosave.md](file:///C:/Projects/Woord/docs/plans/2026-12-27-autosave.md#L48-L50), [Form1.Macros.cs](file:///C:/Projects/Woord/Woord/Form1.Macros.cs#L106-L152), [design.md](file:///C:/Projects/Woord/docs/design.md#L84-L86)
  - **Concrete input**:
    1. **Pre-macro copy deleted mid-macro**: A macro runs `Document.Text = "wiped"; while (true) {}` (or `Editor.CreateNewDocument(); Editor.Dispose();`). Replacing the document clears undo history, sets `Modified = false`, and raises `ModifiedChanged`. If `Changed()` still removes the copy on `!Modified` while paused, the pre-macro copy is deleted before the hang/crash, causing total data loss.
    2. **Post-macro work never autosaved**: A macro edits the document (or replaces it and the user clicks Yes) and finishes normally. The copy held by `Autosave` is still the **pre-macro** snapshot. If `Pause` suppresses `ContentChanged` and `Resume()` does not mark `dirty = true`, Word autosave ("only when something changed since the last copy") never overwrites the pre-macro copy unless the user edits again; a later crash loses all macro changes.
    3. **Stale copy after no-op/reverted macro on unmodified doc**: `Keep` writes a copy even when `!Modified`. If the macro throws before editing (or user clicks No on the replace prompt, restoring `modified == false`), leaving cleanup to the next 1-minute tick leaves a spurious copy on disk for a minute.
    4. **Permanent pause on exception in `DoEvents()` or `LoadDocument(before)`**: An exception at [Form1.Macros.cs](file:///C:/Projects/Woord/Woord/Form1.Macros.cs#L122) (`Application.DoEvents()`) or [Form1.Macros.cs](file:///C:/Projects/Woord/Woord/Form1.Macros.cs#L146) (`LoadDocument(before, ...)`) skips `Resume()` unless it is in a `finally`.
    5. **`Keep` failing on full disk**: If `Keep` deletes the previous autosave copy before creating the new one, a disk-full failure loses the prior autosave copy.
  - **Fix**:
    - While paused, `Changed()` must never delete the copy; only note `dirty = true`.
    - `Keep` must create the new copy first and delete the previous copy only after creation succeeds.
    - Call `Resume()` in a `finally` (unless `Release()` was called for `Broken` or `IsDisposed`). Inside `Resume()`: if `!Modified`, delete the copy immediately; if `Modified`, keep `dirty = true` so the next tick writes the post-macro document (only skipping if the user chose No and restored `before` onto an already-modified document).
  - **Status**: VERIFIED.

---

### 5. Offering, claiming, `/recover`, unreadable/encrypted copies, and cross-format recovery

#### Findings (Question 5)

- **F5 — BLOCKING — Word `OpenRecovered` ignores `LoadDocument` returning `false` (corrupt copy or wrong password) and does not specify how to detect an encrypted copy**
  - **Where**: [2026-12-27-autosave.md](file:///C:/Projects/Woord/docs/plans/2026-12-27-autosave.md#L18-L20), [2026-12-27-autosave.md](file:///C:/Projects/Woord/docs/plans/2026-12-27-autosave.md#L52-L53), [Form1.Macros.cs](file:///C:/Projects/Woord/Woord/Form1.Macros.cs#L196-L216); DevExpress [InnerRichEditDocumentServer.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/InnerRichEditControl/InnerRichEditDocumentServer.cs#L3113-L3129)
  - **Concrete input**:
    1. A Word recovery copy is corrupted/unreadable, or is encrypted and the user mistypes the password (`RichEditDecryptionException`). `RichEditControl.LoadDocument(byte[], DocumentFormat)` catches both exceptions, calls `CreateNewDocument()` (leaving an empty document), and **returns `false` without throwing** (`InnerRichEditDocumentServer.cs:3113-3129`). Because `Form1.Macros.cs:204` ignores the `bool` return (and the plan only mentions checking `LoadDocument` returning `false` for Excel), `OpenRecovered` marks the empty document `Modified = true` and hands `copy` to `Autosave` — 1 minute later autosave **overwrites and deletes the original copy with an empty document**.
    2. For a cancelled password prompt (`LoadDocument` returns `true`, `Encryption.Password` is empty), the plan does not specify how `OpenRecovered` knows the copy was encrypted (for any unencrypted copy, `Encryption.Password` is also empty).
  - **Fix**: Subscribe temporarily to `richEditControl.EncryptedFilePasswordRequested` (or check OLE magic bytes `D0 CF 11 E0`) to record `bool encrypted`, and treat `!richEditControl.LoadDocument(bytes, format) || (encrypted && string.IsNullOrEmpty(richEditControl.Document.Encryption.Password))` as not opened: call `copy.Dispose()` (leaving the file), show the error message, and do not mark `Modified = true` or attach `copy` to `Autosave`.
  - **Status**: VERIFIED.

- **F6 — BLOCKING — VBA macros are silently stripped on `.docm` recovery, macro restore, and `.doc`/`.dot` autosave**
  - **Where**: [2026-12-27-autosave.md](file:///C:/Projects/Woord/docs/plans/2026-12-27-autosave.md#L47-L51), [Form1.Macros.cs](file:///C:/Projects/Woord/Woord/Form1.Macros.cs#L111), [Form1.Macros.cs](file:///C:/Projects/Woord/Woord/Form1.Macros.cs#L146), [Form1.Macros.cs](file:///C:/Projects/Woord/Woord/Form1.Macros.cs#L204-L207); DevExpress [OpenXmlImporter.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentFormats/OpenXml/Import/OpenXmlImporter.cs#L691-L692), [DocmImporter.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentFormats/Docm/Import/DocmImporter.cs#L47-L49), [DocmExporter.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentFormats/Docm/Export/DocmExporter.cs#L54-L56), [DocContentBuilder.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentFormats/Doc/Import/DocContentBuilder.cs#L169)
  - **Concrete input**:
    1. Recovering a `.docm` copy: `Form1.Macros.cs:204` loads with `DocumentFormat.OpenXml` and sets `DefaultFileName = copy.Title + ".docx"`. `OpenXmlImporter.ImportVbaProject()` is an empty no-op (only `DocmImporter` imports `vbaProject.bin`), so VBA macros are dropped on recovery and `CurrentFormat` becomes `OpenXml` (subsequent autosaves write `.docx` and delete the `.docm` copy).
    2. Editing a legacy `.doc` or `.dot` with VBA macros: `DocContentBuilder` loads `VbaProjectContent`, but `CurrentFormat` is `Doc`/`Dot` (not `Docm`/`Dotm`), so the plan saves `.docx`, losing all VBA macros.
    3. Running a Woord macro on a `.docm` and clicking No on the replace prompt: `Form1.Macros.cs:111, 146` snapshots/restores `before` via `DocumentFormat.OpenXml` (also incrementing Revision via `SaveDocument`).
  - **Fix**: Export `.docm` (`DocumentFormat.Docm`) whenever `!EditorLocks.ModelOf(((IRichEditControl)richEditControl).InnerControl).VbaProjectContent.IsEmpty` (analogous to Excel's `HasMacros`) or `CurrentFormat is Docm or Dotm`; in `OpenRecovered`, pass `DocumentFormat.Docm` for `.docm` copies and preserve the `.docm` extension in `DefaultFileName`; in `RunMacro`, snapshot and restore `before` using that same format and `SaveDocumentCore`.
  - **Status**: VERIFIED.

- **F7 — BLOCKING — `SheetForm.InvalidFormatException` (`BeginInvoke(Unreadable)`) wipes a subsequent recovered workbook and deletes its copy**
  - **Where**: [2026-12-27-autosave.md](file:///C:/Projects/Woord/docs/plans/2026-12-27-autosave.md#L41-L44), [2026-12-27-autosave.md](file:///C:/Projects/Woord/docs/plans/2026-12-27-autosave.md#L59-L60), [SheetForm.cs](file:///C:/Projects/Woord/Woord/Sheets/SheetForm.cs#L55), [SheetForm.cs](file:///C:/Projects/Woord/Woord/Sheets/SheetForm.cs#L86-L90); DevExpress [InternalAPI.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraSpreadsheet/DevExpress.Spreadsheet.Core/DocumentModel/InternalAPI.cs#L115-L116)
  - **Concrete input**: Two `.xlsx` copies are left behind: newer `A.xlsx` is corrupt and older `B.xlsx` is valid. User starts an empty Excel window -> clicks Yes on `A` -> `sheet.LoadDocument(bytes, format)` fails, raises `InvalidFormatException` with `e.SourceUri == ""` (memory stream), and returns `false`. `SheetForm.cs:55` posts `BeginInvoke(() => Unreadable("", e.Exception))`. `Offer` keeps `here == true` and asks about `B` -> the queued `BeginInvoke` fires during `B`'s prompt or right after `B` opens, shows `" could not be opened. ..."` (blank name), and calls `sheet.CreateNewDocument()`, wiping `B` out of the window (and with **F9**'s fix, deleting `B`'s recovery copy).
  - **Fix**: Suppress `SheetForm.cs:55`'s `BeginInvoke(Unreadable)` while `OpenRecovered` is calling `LoadDocument`, and report the failure with `copy.Title` synchronously when `LoadDocument` returns `false`.
  - **Status**: VERIFIED.

- **F8 — BLOCKING — Holding all copies during `Offer` conflicts with spawning `Woord.exe /recover <copy>` for extra/other-kind copies**
  - **Where**: [2026-12-27-autosave.md](file:///C:/Projects/Woord/docs/plans/2026-12-27-autosave.md#L41-L44), [Form1.Macros.cs](file:///C:/Projects/Woord/Woord/Form1.Macros.cs#L186-L190), [RecoveryCopy.cs](file:///C:/Projects/Woord/Woord/Macros/RecoveryCopy.cs#L60-L64)
  - **Concrete input**: Two abandoned copies `A` and `B` exist (e.g., an Excel copy `A` and a Word copy `B`, or two Word copies when opening a file). User clicks Yes on `A` (needs `Woord.exe /recover A`):
    - If `Offer` keeps holding `A` until the question loop ends ("All are held during the questions") while spawning `Woord.exe /recover A` immediately, the child calls `RecoveryCopy.Claim(A)` while the parent still holds it -> gets `null` -> fails with `"already open in another window, or it is gone"`.
    - If `Offer` calls `copy.Dispose()` before spawning `Woord.exe /recover A` mid-loop, `A` is unlocked during the child's ~0.5–2 s startup (and while the user answers `B`); another Woord window starting at the same time can claim `A` and ask the user again, where clicking No on the duplicate prompt deletes `A` while the child fails.
  - **Fix**: Hold all copies through the entire question loop and collect paths accepted for new windows in a list (still opening them if the user later clicks Cancel on a subsequent copy). After the loop ends, release each accepted copy right before launching `Program.OpenWindow(Program.Recover, path)`, and in `/recover` retry `RecoveryCopy.Claim` briefly (e.g. up to ~500 ms) in case the child races the parent's `Dispose()`.
  - **Status**: VERIFIED.

- **F10 — SHOULD-FIX — `RecoveryCopy.Abandoned()` must check known extensions before deleting 0-byte files**
  - **Where**: [2026-12-27-autosave.md](file:///C:/Projects/Woord/docs/plans/2026-12-27-autosave.md#L28), [RecoveryCopy.cs](file:///C:/Projects/Woord/Woord/Macros/RecoveryCopy.cs#L54)
  - **Concrete input**: Another version of Woord stores a 0-byte marker or lock file with a different extension in `%APPDATA%\Woord\Recovery`. If `Abandoned()` checks `copy.file.Length == 0` before checking whether the extension is one of `{.docx, .docm, .xlsx, .xlsm, .part}`, it deletes another version's file.
  - **Fix**: Check extension first: delete `.part`; `continue` (leave untouched) for any extension outside `{.docx, .docm, .xlsx, .xlsm}`; only then delete if `copy.file.Length == 0`, else offer.
  - **Status**: VERIFIED.

---

### 6. Assumptions the plan depends on and test coverage

1. **`InnerRichEditDocumentServer.SaveDocumentCore` writes the same file without mutating `DocumentProperties`, `Modified`, Undo, or `CurrentFileName`**
   - Proven by plan's Word window test (`"the revision number, Modified, Undo and the name stay"`).
2. **`InnerControl.IsAnyInplaceEditorActive` detects all editors that `OnBeforeExport` -> `DeactivateEditors(true)` commits (cell, comment, data-validation list)**
   - **Disproven (F3)**. Plan's Excel test only covers `"typing in a cell is not disturbed"`; **no test exists** for comment or data-validation list editors.
3. **Background export does not mutate or disturb the open model (Excel manual calculation, `DocumentCoreProperties`, status-bar `"Saving"` progress, clipboard, drag, IME, Word fields/content controls)**
   - **Disproven for Excel (F4)**. **No test exists** for Excel `DocumentCoreProperties`, Manual-mode recalculation, status bar during autosave, drag, or IME.
4. **Word `ContentChanged` + `ModifiedChanged` capture every change and every return to unmodified (including Undo back to clean, PDF conversion, and post-macro edits)**
   - Partially tested (text change, margin change, save, New, load); **no test exists** for Undo back to clean, PDF conversion (`OpenPdf`), or post-macro edits triggering an updated autosave copy.
5. **`FormClosed` only fires after the user explicitly answered `ConfirmClose()`, and `Disposed` without `FormClosed` catches every other teardown**
   - **No test exists** (no test for `FormClosed` vs `Disposed`, `CloseReason.WindowsShutDown`, or `Application.Exit()` after an unhandled exception — see **F1**).
6. **Macro `Pause`/`Resume`/`Keep`/`Release` preserves the pre-macro copy on replacement+hang/break, updates the copy after a successful macro, and keeps the old copy when `Keep` fails**
   - Plan has `"a macro that ends leaves one copy or none, and one that breaks off leaves the document from before it"`, but **no test exists** for a macro that replaces the document (`Document.Text = ...` setting `Modified = false`) and then breaks/hangs, **no test** that a macro's changes are autosaved afterwards, and **no test** for `Keep` failing while an older copy exists (see **F2**).
7. **Slow-save backoff waits at least 50× the save duration**
   - **No test exists**.
8. **Multi-copy `Offer` (Yes/No/Cancel, holding all copies during questions, concurrent window starts, cross-kind `/recover <copy>` routing), corrupt recovery copies, and VBA preservation on `.docm`/`.xlsm` recovery**
   - Only a manual kill-both-windows check is planned; **no automated test exists** for `Offer` logic, concurrent startups (**F8**), corrupt copies in Word/Excel (**F5**, **F7**), Excel password-cancelled recovery, or `.docm`/`.xlsm` VBA round-trip (**F6**).

BLOCKING: 7, SHOULD-FIX: 4, ACCEPTED-RISK: 1
