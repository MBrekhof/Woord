### Findings

#### Finding 1 — `SHOULD-FIX` — Dangling symbolic link fails with `FileNotFoundException` (regression)
- **Location:** [SafeFile.cs:13](file:///C:/Projects/Woord/Woord/SafeFile.cs#L13)
- **Concrete input:** Saving to an existing symbolic link whose target file does not yet exist (`link.docx -> missing.docx`). `new FileInfo(path).LinkTarget` is non-null, so `File.ResolveLinkTarget(path, returnFinalTarget: true)` tries to open the target and throws `FileNotFoundException`. Before this change, `new FileStream(path, FileMode.Create, ...)` followed the link and created `missing.docx`.
- **Fix:** Resolve the link target iteratively with `File.ResolveLinkTarget(current, returnFinalTarget: false)` (up to a hop cap, e.g. 40) when `returnFinalTarget: true` throws `FileNotFoundException`, so dangling symlinks resolve to the intended target path.
- **Status:** `VERIFIED`

#### Finding 2 — `SHOULD-FIX` — `CopyInto` clears `keep = false` before `to.Dispose()` finishes
- **Location:** [SafeFile.cs:62-69](file:///C:/Projects/Woord/Woord/SafeFile.cs#L62-L69)
- **Concrete input:** Fallback `CopyInto` runs after `File.Replace` failed (including after `ERROR_UNABLE_TO_MOVE_REPLACEMENT` `1176`, where `path` no longer exists). `to.Flush(flushToDisk: true)` returns, line 68 sets `keep = false`, and then `to.Dispose()` at the closing brace throws `IOException` (e.g. a redirector/filter close error). Because `keep` is already `false`, `catch (Exception e) when (keep)` is skipped and `finally` deletes `file.Name` while `SafeFile.Write` reports that the save failed.
- **Fix:** Put `to` in an explicit `using (var to = ...) { ... }` block (or clear `keep = false` in `Write` only after `CopyInto` returns) so `file.Name` is not deleted if closing `to` throws.
- **Status:** `VERIFIED`

#### Finding 3 — `SHOULD-FIX` — Missing `DataValidationInplaceEditor` close in `SheetForm`, and wait cursor never restored in either window (Round 1 Finding 12 partially unfixed)
- **Location:** [SheetForm.cs:135](file:///C:/Projects/Woord/Woord/Sheets/SheetForm.cs#L135), [SheetForm.cs:156-160](file:///C:/Projects/Woord/Woord/Sheets/SheetForm.cs#L156-L160), [Form1.cs:257](file:///C:/Projects/Woord/Woord/Form1.cs#L257)
- **Concrete inputs:**
  1. In `SheetForm`, open a Data Validation dropdown on a cell and press Ctrl+S / F12 or click Save / Save As. Built-in `SaveDocumentCommand.CloseInplaceEditors` ([SaveDocumentCommand.cs:65-87](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraSpreadsheet/DevExpress.Spreadsheet.Core/Commands/File/Common/SaveDocumentCommand.cs#L65-L87)) closes comment, **data-validation**, and cell editors; `SheetForm.FinishTyping` still only closes comment and cell editors, and `SaveCommand`/`SaveAsCommand` bypass `base.ExecuteCore()`.
  2. In both `Form1.SaveTo` and `SheetForm.Save`, `Cursor.Current = Cursors.WaitCursor` is never restored in `finally` (unlike DevExpress's `using (new WaitCursor())` in [InnerRichEditControl.cs:1014](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/InnerRichEditControl/InnerRichEditControl.cs#L1014) and `try/finally` in [InnerSpreadsheetControl.cs:934-942](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraSpreadsheet/DevExpress.Spreadsheet.Core/InnerSpreadsheetControl/InnerSpreadsheetControl.cs#L934-L942)). On an error dialog (`SaveOrTell`) or copy-notice dialog (`SheetForm.cs:146`), the cursor remains a wait cursor until another `WM_SETCURSOR` resets it.
- **Fix:** In `SheetForm.FinishTyping()`, close the validation editor when `((ISpreadsheetControl)sheet).InnerControl.IsDataValidationInplaceEditorActive` via `DeactivateDataValidationInplaceEditor()`. In both `Form1.SaveTo` and `SheetForm.Save`, save `var cursor = Cursor.Current;` and restore `Cursor.Current = cursor;` in `finally`.
- **Status:** `VERIFIED`

#### Finding 4 — `SHOULD-FIX` — `sheet.DocumentSaved` fires before `SafeFile.Write` flushes or commits the file (Round 1 Finding 7 part 4 unfixed)
- **Location:** [SheetForm.cs:58](file:///C:/Projects/Woord/Woord/Sheets/SheetForm.cs#L58), [SheetForm.cs:137-144](file:///C:/Projects/Woord/Woord/Sheets/SheetForm.cs#L137-L144), [InnerSpreadsheetDocumentServer.cs:584-586](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraSpreadsheet/DevExpress.Spreadsheet.Core/InnerSpreadsheetControl/InnerSpreadsheetDocumentServer.cs#L584-L586)
- **Concrete input:** Save or Save As in `SheetForm` where `sheet.SaveDocument(stream, format)` finishes writing to the temporary file, then `SafeFile.Write` throws in `Flush(true)`, `File.Move`, `File.Replace`, or `CopyInto` (e.g. target held open with `FileShare.Read`). Because `SaveDocumentCore` raises `DocumentPropertiesChanged` and `DocumentSaved` before returning, `DocumentSaved` fires for a save that failed, and `SheetForm`'s `sheet.DocumentSaved += (_, _) => ShowTitle()` handler briefly flashes the new/copy filename in the window title before `finally` restores it.
- **Fix:** Remove the `sheet.DocumentSaved` title subscription in `SheetForm` (its `finally` block already calls `ShowTitle()`, and nothing else in `SheetForm` saves workbooks) or guard `ShowTitle` during `Save`.
- **Status:** `VERIFIED`

#### Finding 5 — `ACCEPTED-RISK` — `SafeFile.Write` silently orphans `~xxxxxxxx.tmp` when `File.Delete` fails in `finally`
- **Location:** [SafeFile.cs:43-48](file:///C:/Projects/Woord/Woord/SafeFile.cs#L43-L48)
- **Concrete input:** (a) A folder whose ACL grants `CreateFiles` and `WriteData` on existing files but denies `Delete` (modify-without-delete shared folder): `Create(folder)` creates `~xxxxxxxx.tmp`, `File.Replace` fails with `UnauthorizedAccessException`, `CopyInto` succeeds (`keep = false`), and `finally`'s `File.Delete(file.Name)` throws `UnauthorizedAccessException`, which is swallowed — leaving a full `~xxxxxxxx.tmp` copy behind on every save without telling the user. (b) Antivirus/indexer holds `~xxxxxxxx.tmp` without `FILE_SHARE_DELETE` right after a failed `write`/`Move`/`CopyInto`, causing `File.Delete` to fail silently.
- **Fix:** Swallowing cleanup failure is needed so it does not mask the primary error; no clean fix exists for modify-without-delete folders without probing delete rights upfront.
- **Status:** `VERIFIED`

---

### 1. Round 1 Findings Status

| # | Round 1 finding | Status | Evidence & test verification |
|---|---|---|---|
| 1 | `File.Replace` without backup loses target on `1176` | **FIXED** (modulo Finding 2) | [SafeFile.cs:61-68](file:///C:/Projects/Woord/Woord/SafeFile.cs#L61-L68) sets `keep = !File.Exists(path)` and recreates via `FileMode.OpenOrCreate`; temp is kept and reported if recovery fails. **Test gap:** [SafeFileTests.cs:84-99](file:///C:/Projects/Woord/Woord.Tests/SafeFileTests.cs#L84-L99) is real for mid-copy failure on an existing locked file, but does **not** exercise `!File.Exists(path)` (line 61) or recreating a missing target. |
| 2 | `overwrite: false` not enforced across steps 5–7 | **FIXED** | [SafeFile.cs:15](file:///C:/Projects/Woord/Woord/SafeFile.cs#L15), [L34](file:///C:/Projects/Woord/Woord/SafeFile.cs#L34). [SafeFileTests.cs:58-68](file:///C:/Projects/Woord/Woord.Tests/SafeFileTests.cs#L58-L68) is real and proves pre-check rejects before `write` runs; [MailMergeTests.cs:238-246](file:///C:/Projects/Woord/Woord.Tests/MailMergeTests.cs#L238-L246) tests `FilePerRecord`. (Concurrent race into line 34 `File.Move(..., false)` is not tested.) |
| 3 | `File.Replace` without `ignoreMetadataErrors: true` | **FIXED** | [SafeFile.cs:36](file:///C:/Projects/Woord/Woord/SafeFile.cs#L36). [SafeFileTests.cs:21-40](file:///C:/Projects/Woord/Woord.Tests/SafeFileTests.cs#L21-L40) proves normal NTFS replace preserves creation time and ACL; SMB/FAT metadata-error path is untested (accepted). |
| 4 | `ResolveLinkTarget` throws on new files | **NOT FIXED** (dangling symlinks; fixed for normal new files) | [SafeFile.cs:13](file:///C:/Projects/Woord/Woord/SafeFile.cs#L13) fixes normal new files (tested by [SafeFileTests.cs:23](file:///C:/Projects/Woord/Woord.Tests/SafeFileTests.cs#L23)), but still throws on dangling symlinks (Finding 1). [SafeFileTests.cs:128-137](file:///C:/Projects/Woord/Woord.Tests/SafeFileTests.cs#L128-L137) silently skips without admin/Dev Mode (`catch (IOException) { return; }`). |
| 5 | Re-opening closed temp file for `Flush(true)` | **FIXED** / **OBSOLETE** | [SafeFile.cs:27-33](file:///C:/Projects/Woord/Woord/SafeFile.cs#L27-L33) flushes the single open `FileStream` before closing. Exercised by every `SafeFileTests` and `SheetFormTests` save. |
| 6 | 2x space, `SetLength` after copy, OneDrive | **FIXED** (`SetLength`) / **OBSOLETE** (2x space, OneDrive accepted) | [SafeFile.cs:66](file:///C:/Projects/Woord/Woord/SafeFile.cs#L66) calls `to.SetLength(from.Length)` after `CopyTo`. [SafeFileTests.cs:71-76](file:///C:/Projects/Woord/Woord.Tests/SafeFileTests.cs#L71-L76) writes shorter `"second"` over `"a long first version"` while open elsewhere — real and proves truncation. |
| 7 | Temp name leaked into Spreadsheet files/events | **NOT FIXED** (part 4: `DocumentSaved` pre-commit; parts 1–3 fixed) | [SheetForm.cs:136-138](file:///C:/Projects/Woord/Woord/Sheets/SheetForm.cs#L136-L138) streams with real `CurrentFileName` set beforehand, fixing `CELL("filename")`, headers, `absPath`, and links; `DocumentSaved` still fires pre-commit (Finding 4). **Test gap:** [SheetFormTests.cs:67-81](file:///C:/Projects/Woord/Woord.Tests/SheetFormTests.cs#L67-L81) checks `CurrentFileName` in `BeforeExport` (skipping `.pdf`) rather than evaluating `CELL("filename")` or inspecting saved XML/PDF. |
| 8 | PDF `/Title` becomes `~xxxxxxxx` | **FIXED** | [SafeFile.cs:29](file:///C:/Projects/Woord/Woord/SafeFile.cs#L29) passes `BufferedStream` so `stream as FileStream` in [RichEditPrintingDocument.cs:293](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/Printing/RichEditPrintingDocument.cs#L293) is `null`. **Test gap:** [SafeFileTests.cs:198](file:///C:/Projects/Woord/Woord.Tests/SafeFileTests.cs#L198) checks `~` only on HTML/MHT, not PDF metadata. |
| 9 | MHT embeds `~xxxxxxxx`, `Html.TargetUri` restore | **FIXED** | [Form1.cs:258](file:///C:/Projects/Woord/Woord/Form1.cs#L258) passes `path` via `ExportParameters.TargetUri` per export without mutating options. [SafeFileTests.cs:183-200](file:///C:/Projects/Woord/Woord.Tests/SafeFileTests.cs#L183-L200) is real and checks HTML `_files` creation and absence of `~` in both HTML and MHT. |
| 10 | RichEdit title flash, revision, `isSaveAs` on first Ctrl+S | **FIXED** | [Form1.cs:243-261](file:///C:/Projects/Woord/Woord/Form1.cs#L243-L261) updates name/format/`Modified` only after `SafeFile.Write` and passes `saveAs: true` whenever the dialog runs. [SafeFileTests.cs:159-189](file:///C:/Projects/Woord/Woord.Tests/SafeFileTests.cs#L159-L189) proves failed-save state preservation and `saveAs: true` revision reset (first-time `Save()` dialog path is manually measured). |
| 11 | Excel template has name + `CurrentFormat == Undefined` | **FIXED** | [Form1.cs:243](file:///C:/Projects/Woord/Woord/Form1.cs#L243), [SheetForm.cs:129](file:///C:/Projects/Woord/Woord/Sheets/SheetForm.cs#L129). **Test gap:** [SheetFormTests.cs:83-87](file:///C:/Projects/Woord/Woord.Tests/SheetFormTests.cs#L83-L87) only asserts `CurrentFormat == Undefined` after `LoadDocument`; it never calls `form.Save()` to prove the template isn't overwritten (manually measured). |
| 12 | Wait cursor, owner/services, commands, DataValidation editor | **NOT FIXED** | Owner, services, and command inheritance are done ([Form1.cs:248-249,287-309](file:///C:/Projects/Woord/Woord/Form1.cs#L248-L249), [SheetForm.cs:152-153,174-201](file:///C:/Projects/Woord/Woord/Sheets/SheetForm.cs#L152-L153)), but wait-cursor restore and `DataValidationInplaceEditor` close are missing (Finding 3). No test invokes `SheetForm`'s `SaveCommand`/`SaveAsCommand` or `AskWhere`. |
| 13 | Comment pane Ctrl+S bypasses command factory | **OBSOLETE** | Accepted: Woord has no comment pane. |
| 14 | Direct `richEditControl.SaveDocument()` in `ConfirmClose` and test | **FIXED** | [Form1.cs:274](file:///C:/Projects/Woord/Woord/Form1.cs#L274) calls `SaveOrTell()`, `Save()` throws, and [SafeFileTests.cs:162-175](file:///C:/Projects/Woord/Woord.Tests/SafeFileTests.cs#L162-L175) exercises `form.Save()`, `form.SaveTo()`, and `FileSave` command (real test). `ConfirmClose` itself has no automated test. |
| 15 | Print Preview exports bypass `SafeFile` | **OBSOLETE** | Accepted per prompt. |

---

### 2. Exception Walk Through `SafeFile.Write`

Tracing every throw site in [SafeFile.cs](file:///C:/Projects/Woord/Woord/SafeFile.cs#L10-L69):

- **Lines 12–16** (`GetFullPath`, `LinkTarget`/`ResolveLinkTarget`, `overwrite` check, `ReadOnly` check): nothing created, target untouched. Dangling symlink fails here (Finding 1).
- **Lines 20–22** (`Create(folder)` / `Create(Path.GetTempPath())`): on `UnauthorizedAccessException` with `exists`, falls back to `%TEMP%`; with `!exists`, throws `"Woord is not allowed to write in {folder}."`; on `IOException` (disk full, read-only drive, missing directory), propagates directly. Nothing created, target untouched.
- **Lines 27–33** (`write(stream)`, `stream.Flush()`, `file.Flush(flushToDisk: true)`, `file.Dispose()`): `keep` is `false`; `file` closes, `finally` deletes `file.Name`, target untouched. Original exception propagates cleanly.
- **Line 34** (`!exists`: `File.Move(file.Name, path, overwrite)`): `keep` is `false`; on failure (including concurrent file creation when `!overwrite`), `finally` deletes `file.Name`, existing file (if any) untouched.
- **Line 36** (`exists`: `File.Replace(file.Name, path, null, ignoreMetadataErrors: true)`):
  - Catches `IOException` and `UnauthorizedAccessException` and delegates to `CopyInto(path, file.Name, out keep)`.
  - **If `File.Replace` broke off leaving `path` gone (`1176`):** `CopyInto` line 61 sets `keep = !File.Exists(path)` (`true`) immediately before touching either file. Because `out bool keep` aliases `Write`'s local, any exception at lines 62 (`OpenRead`), 63 (`OpenOrCreate`), 65 (`CopyTo`), 66 (`SetLength`), or 67 (`Flush`) enters `catch (Exception e) when (keep)` (CLR filter pass runs before `CopyInto`'s `using` `finally` blocks, and even if `to.Dispose()` throws a second exception during unwind, `keep` remains `true`). `file.Name` is **not** deleted, and the message gives `file.Name`. Minor wording note: if `1176` left `path` missing and line 62/63 fails, saying `"{path} may be damaged now"` is slightly imprecise (it is missing), though telling the user `"What you saved is in {file.Name}"` gives the recovery location.
  - **If `File.Replace` failed leaving `path` intact** (locked with `FileShare.Read`, ACL, cross-volume from `%TEMP%`): line 61 sets `keep = false`. If line 62 or 63 fails (e.g. sharing violation on `OpenOrCreate`), `keep` stays `false`, `finally` deletes `file.Name`, target is untouched, and original exception propagates. Once `to` opens (line 64 sets `keep = true`), any mid-copy/truncate/flush failure keeps `file.Name` and tells the user `path` may be damaged and where the whole copy is.
  - **Line 68–69 (`keep = false` before `to.Dispose()`):** Finding 2.
- **Lines 45–47 (`finally` `File.Delete`):** silently swallows `IOException`/`UnauthorizedAccessException`, leaving `~xxxxxxxx.tmp` behind without telling the user in modify-without-delete folders or on AV lock (Finding 5).

---

### 3. `Form1.SaveTo` and `SheetForm.Save` vs DevExpress Source

**`Form1.SaveTo` ([Form1.cs:255-262](file:///C:/Projects/Woord/Woord/Form1.cs#L255-L262)) vs `InnerRichEditDocumentServer.SaveDocumentToFile` ([InnerRichEditDocumentServer.cs:3531-3541](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/InnerRichEditControl/InnerRichEditDocumentServer.cs#L3531-L3541)):**
- **Events & options order:** `SaveDocumentToStream` runs `DocumentModel.OnSave(isSaveAs)` then `DocumentModel.SaveDocument(stream, parameters)` (`BeforeExport` / `AfterExport` / `OnDocumentSourceChanged`), matching DevExpress. `CurrentFileName`, `CurrentFormat`, and `Modified = false` now run *after* `SafeFile.Write` commits instead of before stream close (strictly safer on failure).
- **Missing / different:**
  1. `Cursor.Current = Cursors.WaitCursor` is never restored (Finding 3).
  2. `SaveDocumentToFile` uses `GetFullName(stream, fileName)` (always full path) and honors a non-empty `DocumentModel.DocumentExportOptions.GetOptions(format)?.TargetUri`; `SaveTo` passes raw `path` directly (only matters if a relative path is loaded via CLI `woord.exe page.html` and saved as HTML, or if a macro sets `Options.Export.*.TargetUri`).
  3. `CanSaveToCurrentFileName` is not checked in `Form1.Save` (hardcoded `true` in 26.2.3, [DocumentSaveOptions.cs:145](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/Options/DocumentSaveOptions.cs#L145)).
- **Encryption / password:** Unaffected. `OpenXmlExporter` ([OpenXmlExporter.cs:340](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentFormats/OpenXml/Export/OpenXmlExporter.cs#L340)) and `DocExporter` ([DocExporter.cs:202](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentFormats/Doc/Export/DocExporter.cs#L202)) fall back to `DocumentModel.Encryption` when no `EncryptionSettings` parameter is supplied, same as `SaveDocumentToFile`.
- **Stream behavior:** `SafeFile.Create` opens `FileAccess.ReadWrite`, so `BufferedStream` supports read/write/seek. Verified across all RichEdit exporters (`OpenXml`, `Doc`, `Rtf`, `PlainText`, `Html`, `Mht`, `WordML`, `OpenDocument`, `EPub`, `Pdf`, `OpenXmlExportEncryptionHelper`): none closes the passed stream (`Html`/`Mht` flush their `StreamWriter` without closing; `PdfExportDocument` passes `closeStream: false`), and `SafeFileTests` runs every exporter through `stream.Flush()` + `file.Flush(true)`.

**`SheetForm.Save` ([SheetForm.cs:124-148](file:///C:/Projects/Woord/Woord/Sheets/SheetForm.cs#L124-L148)) vs `InnerSpreadsheetDocumentServer.SaveDocument` ([InnerSpreadsheetDocumentServer.cs:559-588](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraSpreadsheet/DevExpress.Spreadsheet.Core/InnerSpreadsheetControl/InnerSpreadsheetDocumentServer.cs#L559-L588)):**
- **Events & options order:** `(CurrentFileName, CurrentFormat)` are set before export and restored in `finally` on failure or copy, matching DevExpress's `try/catch` and preserving `CELL("filename")`, PDF `&F`/`&Z` headers, `<x15ac:absPath>`, and external links. However, `sheet.SaveDocument(stream, format)` raises `DocumentPropertiesChanged` and `DocumentSaved` inside `SafeFile.Write` before disk commit (Finding 4), and passes `String.Empty` as `ExportParameters.TargetUri` (no Save As dialog format in Spreadsheet reads `TargetUri`; HTML is filtered out by `DocumentExportHelper.CreateExportFilters`).
- **Missing / different:**
  1. `DataValidationInplaceEditor` is not closed and `Cursor.Current` is not restored (Finding 3).
  2. `CanSaveToCurrentFileName` is not checked (hardcoded `true` in 26.2.3, [DocumentSaveOptions.cs:136](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraSpreadsheet/DevExpress.Spreadsheet.Core/Options/DocumentSaveOptions.cs#L136)).
- **Encryption / password:** Unaffected. `OpenXmlExporter` ([OpenXmlExporter.cs:826](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraSpreadsheet/DevExpress.Spreadsheet.Core/DocumentFormats/OpenXml/Export/OpenXmlExporter.cs#L826)) and `XlsExporter` ([XlsExporter.cs:484-498](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraSpreadsheet/DevExpress.Spreadsheet.Core/DocumentFormats/Xls/Export/XlsExporter.cs#L484-L498)) read `Workbook.Properties.Encryption` / `Options.Password`.
- **Stream behavior:** Verified across Spreadsheet exporters (`OpenXml`, `Xlsm`, `Xlsb`, `Xls`, `Xltx`, `Xltm`, `Xlt`, `XmlSpreadsheet2003`, `Txt`, `Csv`, `Pdf`): none closes the stream (`PdfExportDocument` passes `closeStream: false`), and `SheetFormTests` runs all dialog formats through `SafeFile.Write`.

---

### 4. `Modified`, Title, and Current Name

- **After a failure:**
  - `Form1`: `SafeFile.Write` throws before lines 259–261; `Modified` stays `true`, `CurrentFileName`/`CurrentFormat` stay unchanged, title keeps its old name and `*`, `SaveOrTell` shows error and returns `false`.
  - `SheetForm`: `workbook` stays `false`; `finally` restores `(CurrentFileName, CurrentFormat)` and calls `ShowTitle()`, `Modified` stays `true`, title keeps old name and `*` (after a brief title flash if failure happens post-export via Finding 4), `SaveOrTell` shows error and returns `false`.
- **After a cancelled dialog:**
  - Both windows return `false` before touching `CurrentFileName`, `CurrentFormat`, `Modified`, or title.
- **After a copy as PDF or CSV:**
  - `Form1` **Export to PDF** ([Form1.cs:204-227](file:///C:/Projects/Woord/Woord/Form1.cs#L204-L227)): leaves `Modified`, title, and `CurrentFileName` unchanged. (`Form1` **Save As -> PDF** sets `CurrentFileName = *.pdf`, `CurrentFormat = Pdf`, `Modified = false`, title `*.pdf - Woord` — unchanged from DevExpress's built-in `SaveDocumentAs`.)
  - `SheetForm` **Save As -> PDF/CSV** (and `.txt`/`.xml`): `IsSheet(path)` is `false`, so `Modified` stays as it was, `finally` restores `(CurrentFileName, CurrentFormat)` and title; if `Modified` is `true`, shows the copy notice and returns `false`.
- **Closing the window with Yes:**
  - `Form1.OnFormClosing` -> `ConfirmClose` -> `SaveOrTell()`: closes only if save succeeds; on cancel or failure returns `false`, sets `e.Cancel = true`, window stays open with `Modified == true` and `*`.
  - `SheetForm.OnFormClosing` -> `FinishTyping()` && `ConfirmClose()` -> `SaveOrTell()`: closes only if a workbook format was saved (`!sheet.Modified`); on invalid formula, cancel, failure, or choosing a copy (PDF/CSV/TXT/XML), returns `false`, sets `e.Cancel = true`, window stays open with `Modified == true`, old name, and `*`.

---

### 5. Mail Merge

- **One file per record never replaces a file:** Yes. [MergeOutput.cs:26](file:///C:/Projects/Woord/Woord/MailMerge/MergeOutput.cs#L26) calls `Save(..., FreePath(...), overwrite: false, cancellation)`, which calls `SafeFile.Write(..., overwrite: false)`. [SafeFile.cs:15](file:///C:/Projects/Woord/Woord/SafeFile.cs#L15) refuses if the file already exists, and [SafeFile.cs:34](file:///C:/Projects/Woord/Woord/SafeFile.cs#L34) commits exclusively via `File.Move(file.Name, path, overwrite: false)` — never entering `File.Replace` or `CopyInto`.
- **Cancelling leaves nothing behind:** Yes for the in-progress file (and for `OneFile`, the pre-existing target is preserved). `cancellation.ThrowIfCancellationRequested()` runs inside `SafeFile.Write`'s `write` callback before `File.Move`/`File.Replace`, so `keep` is `false` and `finally` deletes `~xxxxxxxx.tmp`. In `FilePerRecord`, earlier completed records stay on disk (same as before and documented in [Form1.MailMerge.cs:136](file:///C:/Projects/Woord/Woord/Form1.MailMerge.cs#L136)). Proven by [MailMergeTests.cs:186-210](file:///C:/Projects/Woord/Woord.Tests/MailMergeTests.cs#L186-L210) and [L264-272](file:///C:/Projects/Woord/Woord.Tests/MailMergeTests.cs#L264-L272).

---

### 6. Assumptions the Change Depends On

1. **DevExpress internal members accessed via `[UnsafeAccessor]` / `InnerControl` stay compatible across upgrades:**
   - `InnerRichEditDocumentServer.SaveDocumentToStream`: proven by `SafeFileTests.The_window_saves_without_risking_the_old_file`.
   - `Form1.Save`'s `DocumentExportHelper(EditorLocks.ModelOf(...))` and `SheetForm.AskWhere`'s `DocumentExportHelper(((ISpreadsheetControl)sheet).InnerControl.DocumentModel)`: **none exists** (only `EditorLocks` itself is tested in `MacroTests`; dialog wiring was only manually measured).
2. **`File.Replace(..., null, ignoreMetadataErrors: true)` and `Flush(flushToDisk: true)` behave safely on SMB shares, FAT32/exFAT, and OneDrive Files On-Demand:** **none exists** (accepted per prompt).
3. **`CopyInto` recovers or preserves `~xxxxxxxx.tmp` when `File.Replace` leaves no target (`1176`):** **none exists** (`SafeFileTests.Says_where_the_text_is_when_writing_into_an_open_file_breaks_off` only tests `File.Exists(path) == true`).
4. **Password-protected / encrypted documents keep their encryption when exported via stream through `BufferedStream`:** **none exists** (verified by DevExpress source inspection only).
5. **Spreadsheet `=CELL("filename")`, PDF `&F`/`&Z` headers/footers, `<x15ac:absPath>`, and external links contain the real filename (not `~xxxxxxxx.tmp` or `%TEMP%`) in the saved file:** **none exists** (`SheetFormTests` only reads `CurrentFileName` during `BeforeExport` and skips `.pdf`).
6. **PDF `/Title` metadata does not contain `~xxxxxxxx` for Save As -> PDF, Export to PDF, and Mail Merge to PDF:** **none exists** (`SafeFileTests` only checks `~` in HTML/MHT; `MailMergeTests.File_per_record_as_pdf` only checks `IsPdf`).
7. **Saving an opened Excel template (`.xltx`/`.xltm`/`.xlt`) prompts via Save As instead of overwriting the template:** **none exists** (`SheetFormTests` only checks `CurrentFormat == Undefined`, never calls `form.Save()` on it; manually measured).
8. **Symlinks stay symlinks on save:** `SafeFileTests.A_link_stays_a_link` — **conditionally skipped** on machines without symlink privilege (`catch (IOException) { return; }`), and **none exists** for dangling symlinks.
9. **`ConfirmClose` in both windows and `SaveCommand`/`SaveAsCommand` in `SheetForm` route properly through `SaveOrTell`:** **none exists** (`SafeFileTests` tests `FileSave` on `Form1`; `SheetFormTests` calls `form.Save(...)` directly).
10. **DevExpress AI behaviors (`DevExpress.AIIntegration.WinForms.dll`) never save or export files directly:** **none exists** (source not present under `Sources\Win`).

BLOCKING: 0, SHOULD-FIX: 4, ACCEPTED-RISK: 1
