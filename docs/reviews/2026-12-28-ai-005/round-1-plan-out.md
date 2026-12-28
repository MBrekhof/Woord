### 1. Position-from-length calculations after `Delete` or `InsertText`

Auditing every position/length calculation in [DocumentTools.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.cs), [DocumentTools.Charts.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.Charts.cs), [DocumentTools.Images.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.Images.cs), and [Markdown.cs](file:///C:/Projects/Woord/Woord/Ai/Markdown.cs):

- **[Markdown.cs](file:///C:/Projects/Woord/Woord/Ai/Markdown.cs#L44-L55) (`InsertBlocks`) — BROKEN:**
  - Line 52 (`var nothingFollows = document.Paragraphs.Get(document.CreatePosition(end)).Range.End.ToInt() == end + 1`): in [DocumentTools.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.cs#L258-L264), `Delete` leaves non-AI deleted text at `[start .. start + length)`. `InsertHtmlText` inserts `html + "<p>&#167;</p>"` before it, so the sentinel paragraph holds `[ins "§"][del "Old"]\r\n`. `Range.End` is `end + length + 1`, so `nothingFollows` is `false`, `extra` becomes `1`, and `[ins "\r\n"]` is left behind — **producing an empty line on Accept whenever the old paragraph mark is not deleted** (including the last paragraph of the document or of a table cell, which the plan explicitly skips). Concrete call: document `"Old"`, `replace_text("Old", "# Heading")` -> Accept leaves `"Heading\r\n\r\n"`.
  - Line 44 (`if (!joinsText && start > document.Paragraphs.Get(position).Range.Start.ToInt())`): if a paragraph begins with deleted text (`[del "Old "]Live`), `start` is after `[del "Old "]`, so `start > Range.Start` is true and `InsertBlocks` inserts an extra `\r\n` before the block. Concrete call: `[del "Old "]Live`, `replace_text("Live", "# Heading")` -> Accept leaves an empty paragraph before `"Heading"`.
- **[DocumentTools.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.cs#L252-L256), [L272](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.cs#L272), [L277-L286](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.cs#L277-L286) (`Break` after `Delete` or `InsertText`) — BROKEN:**
  - `Break` checks `position > paragraph.Start && position < paragraph.End - 1` against raw paragraph bounds that still include deleted runs.
  - Concrete call 1 (inline replace with trailing `\n`): document `"Hello"`, `replace_text("Hello", "World\n")`. After lines 270–271, the paragraph is `[del "H"][ins "World"][del "ello"]\r\n`. `added.End` is `6 < paragraph.End - 1 (10)`, so `Break` inserts `[ins "\r\n"]` before `[del "ello"]`. Accept leaves `"World\r\n\r\n"` (2 paragraphs instead of 1).
  - Concrete call 2 (empty-trim replace with `\n`): document `"Alpha Hello"`, `replace_text("Hello", "\n")`. `Delete` leaves `"Alpha [del "Hello"]\r\n"`. `first` is `6 < 11`, so `Break` inserts `[ins "\r\n"]`; Accept leaves `"Alpha \r\n\r\n"` instead of `"Alpha "`.
  - Concrete call 3 (leading `\n` after deleted text): paragraph `[del "Old "]Hello`, `replace_text("Hello", "\nWorld")` -> `start (4) > paragraph.Start (0)` inserts `[ins "\r\n"]`; Accept leaves an empty paragraph before `"World"`.
- **[DocumentTools.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.cs#L114-L120) (`OwnParagraph`) & [L216-L221](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.cs#L216-L221) (`InsertText`) — BROKEN on deleted-only paragraphs:**
  - `end + 1` after `InsertText(end, "\r\n")` is still valid (inserting `\r\n` always adds 1). However, `if (paragraph.Range.Length > 1)` treats a paragraph containing only deleted text (`[del "Old"]\r\n`) as non-empty and splits it. Concrete call: last paragraph is `[del "Old"]\r\n`, `insert_text("New", at_end: true)` or `insert_chart(..., at_end: true)` -> Accept leaves an extra empty paragraph before `"New"` / the chart.
- **[DocumentTools.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.cs#L172) (`ReplaceText` shared `\n` trimming) — BROKEN across hidden deletions:**
  - `document.CreateRange(range.Start.ToInt() + front, range.Length - front - back)` assumes each matched leading/trailing `\n` advances by 1 raw log position. Concrete call: `"\r\n"` + `[del "Old"]` + `"\r\n"` matched in `SimpleMarkup` by `replace_text("\n\n", "\nNew\n")` -> `front = 1, back = 1` leaves `[del "Old"]` inside `part`.
- **Still right:**
  - [DocumentTools.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.cs#L267-L271) (`Replace` inline `inserted = document.Range.Length - before`, `start + 1 + inserted`): pre-existing deleted text does not change during `Markdown.Insert`, and any `{{Name}}` deleted inside `AddMergeFields` was just inserted by `"Woord AI"` and is physically removed (`IsInsertedBy("Woord AI") == true`), so `inserted` equals the exact shift.
  - [DocumentTools.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.cs#L231-L233) (`InsertText` at cursor `at + part.Range.Length - size`): same reason (except `Break` on line 233 has the raw-bounds bug above if the paragraph has leading/trailing deleted text).
  - [Markdown.cs](file:///C:/Projects/Woord/Woord/Ai/Markdown.cs#L58-L64) (`InsertInline`): no `Delete`.
  - [Markdown.cs](file:///C:/Projects/Woord/Woord/Ai/Markdown.cs#L91-L101) (`AddMergeFields`): deletes only `{{Name}}` just inserted by the same author, so `Delete` physically removes it.
  - [DocumentTools.Charts.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.Charts.cs#L130-L135) (`Insert`) & [L160-L162](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.Charts.cs#L160-L162) (`Edit`): inserts at `at + 1` before deleting `[at, 1)`, so `at` stays valid whether `Delete` removes or marks deleted.

---

### 2. `TrackChanges.Enabled` and `Options.Annotations.Author` around `BeginUpdate`/`EndUpdate`

- **When the editor reads them (VERIFIED):** Synchronously during each edit inside `change()`, **not** deferred to `EndUpdate()`:
  - [HistoryItem.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentModel/History/HistoryItem.cs#L51) (`RichEditHistoryItem` ctor captures `PieceTable.ShouldTrackChanges` -> `DocumentTrackChangesOptions.Enabled`).
  - [TextRangeHistory.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentModel/History/TextRangeHistory.cs#L111-L118) (`RunInsertedHistoryItem.AfterExecute` reads `AnnotationOptions.Author`).
  - [DeleteContentOperation.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentModel/DeleteContentOperation.cs#L204) & [DeleteParagraphOperation.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentModel/DeleteParagraphOperation.cs#L472-L513) read both immediately.
  - [TrackChangesDecoratorFactory.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentModel/TrackChanges/TrackChangesDecoratorFactory.cs#L217-L220) reads both when formatting history items execute.
  - During `EndUpdate()` ([Document.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/Api/Native/Document.cs#L943-L948)), `TextRunSplitHistoryItem` inherits existing revisions ([TextRangeHistory.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentModel/History/TextRangeHistory.cs#L546-L547)) and does not read `TrackChanges.Enabled` or `Author`.
  - Both setters fire empty/non-layout `OnChanged` handlers ([DocumentModel.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentModel/DocumentModel.cs#L2114-L2131)), so setting and restoring **inside** `BeginUpdate()`/`EndUpdate()` with an inner `try/finally` ensures both are restored before `EndUpdate()` raises `ContentChanged`/`ModifiedChanged` and even if `change()` throws.
- **Undo (`History`) (VERIFIED):** Neither property creates a `HistoryItem` ([TrackChangesOptions.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/Options/TrackChangesOptions.cs#L448-L458), [AnnotationOptions.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/Options/AnnotationOptions.cs#L130-L141)). Neither enters Undo.
- **`Modified` (VERIFIED):** `DocumentModel.Modified` is `History.Modified` ([DocumentModel.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentModel/DocumentModel.cs#L962)). Toggling either property never marks the document modified.
- **Saved document & recovery copy ([Autosave.cs](file:///C:/Projects/Woord/Woord/Autosave.cs), [Form1.cs](file:///C:/Projects/Woord/Woord/Form1.cs#L99-L107)) (VERIFIED):**
  - `Options.Annotations.Author` is **not** written as a document setting; it is only written onto each created revision (`w:author="Woord AI"`).
  - `TrackChanges.Enabled` **is** written into `word/settings.xml` as `<w:trackRevisions/>` ([WordProcessingMLBaseExporter.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentFormats/OpenXml/Export/WordProcessingMLBaseExporter.cs#L4183-L4191)) by both `SaveTo` ([Form1.cs](file:///C:/Projects/Woord/Woord/Form1.cs#L316)) and `TakeSnapshot` ([Form1.cs](file:///C:/Projects/Woord/Woord/Form1.cs#L99-L107)), and re-imported on load ([DestinationSettings.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentFormats/OpenXml/Import/DestinationSettings.cs#L195-L197)).
  - Because `Change` runs synchronously on the UI thread via `OnUiThread` ([DocumentTools.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.cs#L297-L306)), no tool shows a modal dialog inside `Change` (`InsertImage` shows its dialog before `Change` in [DocumentTools.Images.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.Images.cs#L29-L36)), and `Autosave` uses a WinForms UI-thread `Timer` ([Autosave.cs](file:///C:/Projects/Woord/Woord/Autosave.cs#L36)), `TakeSnapshot` cannot interleave with `Change` — **provided** `TrackChanges.Enabled` is restored in `finally` before `EndUpdate()`. If leaked on error or restored after `EndUpdate()`, `<w:trackRevisions/>` would enter the saved file and recovery copy.

---

### 3. Deleting text inserted as a tracked change (by chat, user, or another author)

DevExpress checks author equality per run in [DeleteParagraphOperation.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentModel/DeleteParagraphOperation.cs#L471-L481) (`run.IsInsertedBy(DocumentModel.AnnotationOptions.Author)`, comparing `(author ?? DefaultAuthor) == AuthorOrDefault` in [Revision.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentModel/TrackChanges/Revision.cs#L88-L90)):

1. **Inserted by the chat itself (`"Woord AI"`):** `IsInsertedBy("Woord AI")` is `true`, so DevExpress **physically deletes** the runs (and any paragraph mark inserted by `"Woord AI"`) with no `DeleteRevision`.
   - Inline replace works for text, though Reject on the second edit removes the text altogether rather than restoring the first AI insertion.
   - Deleting a whole AI-inserted paragraph (including its paragraph mark, per the plan) **removes the paragraph immediately before `Markdown.Insert` runs**, shifting `first` into the next paragraph (or into a table cell — see §4).
   - If only the paragraph mark was inserted by `"Woord AI"` (e.g. `insert_text` split an existing paragraph, placing the new `\r\n` on the first paragraph), deleting that paragraph + its `\r\n` physically deletes `\r\n` and immediately calls `MergeParagraphWithNext` (see §4).
2. **Inserted by the user (`""` / user's name) or another author:** `IsInsertedBy("Woord AI")` is `false`, so DevExpress **leaves the runs in place** carrying both the original `InsertRevision` and a new `DeleteRevision("Woord AI")`.
   - This breaks [DocumentTools.Charts.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.Charts.cs#L152-L156): it checks `r.Type == RevisionType.Inserted` without checking `r.Author`, assuming any tracked-inserted chart will vanish on `Delete`. When the user or another author inserted the chart, it actually stays crossed out with its comments/bookmarks, and `Edit` inserts a second copy with **duplicate comments and bookmarks**.
3. **Already deleted by the user or another author:**
   - In **All Markup** view mode, `FindAll` **matches deleted text** ([VisibleTextFilters.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentModel/VisibleTextFilters.cs#L160-L182), [TextSearch.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentModel/TextSearch.cs#L204)), contradicting the plan's measurement.
   - Whenever `Delete` spans an already-deleted run (either directly in `AllMarkup`, or bridged across a hidden deletion in `SimpleMarkup`), `MarkRunsAsDeleted` ([DeleteParagraphOperation.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentModel/DeleteParagraphOperation.cs#L511-L519), [TextRangeHistory.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentModel/History/TextRangeHistory.cs#L406-L409)) **overwrites that run's `DeleteRevision` author with `"Woord AI"`**.

---

### 4. Deleting the paragraph mark as well

**General bug across all non-last locations (VERIFIED):** In [DeleteContentOperation.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentModel/DeleteContentOperation.cs#L204-L213), whenever `TrackChanges.Enabled == true` and `Delete` ends on paragraph `P`'s paragraph mark (`P != Last`), DevExpress unconditionally executes:
```csharp
PieceTable.Paragraphs[endPosition.ParagraphIndex + 1].ParagraphStyleIndex = startParagraphStyleIndex;
```
That overwrites paragraph `P + 1`'s style with `P`'s style (tracked as a `ParagraphPropertiesChangeRevision` by `"Woord AI"`), so **Accept damages `P + 1`'s style** whenever `P` and `P + 1` have different styles (e.g. Normal followed by Heading 1, or Heading 1 followed by Normal).

By location:
- **Before a table:**
  - `DeleteContentOperation.cs:211` overwrites the paragraph style of cell `(0, 0)`'s first paragraph with `P`'s style.
  - If `P` was inserted by `"Woord AI"`, `Delete` physically removes `P` before `Markdown.Insert`; `first` moves **inside cell `(0, 0)`**, so the replacement heading/list/table is inserted inside the table cell. If `P` sat between two tables, `DeleteParagraphOperation.ProcessParagraphs` ([L320-L329](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentModel/DeleteParagraphOperation.cs#L320-L329)) immediately calls `JoinTables`, merging the two tables.
  - If `P` has original text + an AI-inserted `\r\n` (created by a prior `insert_text(..., after: ...)`), `DeleteParagraph` ([L382-L383](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentModel/DeleteParagraphOperation.cs#L382-L383)) physically deletes `\r\n` and calls `MergeParagraphWithNext(P)` **without** checking `IsMergeParagraphWithTable`, merging a non-table paragraph with cell `(0, 0)`.
- **In a table cell:**
  - *Last (or only) paragraph of the cell:* The plan skips deleting the paragraph mark here, so [Markdown.cs](file:///C:/Projects/Woord/Woord/Ai/Markdown.cs#L52-L54) still sets `nothingFollows = false` due to `[del "Old"]` and **still leaves an empty line in the cell after Accept**. (Note: even if you did pass the cell's last paragraph mark to `Delete`, `ProcessParagraphsInTableCore` at [DeleteParagraphOperation.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentModel/DeleteParagraphOperation.cs#L342-L358) refuses to delete it when `AllowDeleteTableCells == false`, while `DeleteContentOperation.cs:211` would still overwrite the **next cell's** first paragraph style.)
  - *Non-last paragraph of a multi-paragraph cell:* Hits `DeleteContentOperation.cs:211` style overwrite on the next paragraph in the cell, and the same AI-inserted paragraph disappearance / `MergeParagraphWithNext` hazards.
- **In a list:**
  - `DeleteContentOperation.cs:211` overwrites `P + 1`'s style with `P`'s style.
  - If `P` has original text + an AI-inserted `\r\n`, `MergeParagraphWithNext` runs `ProcessNumberingRun` ([DeleteParagraphOperation.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentModel/DeleteParagraphOperation.cs#L167-L180)), pulling a non-list `P + 1` into `P`'s list, or stripping numbering from a list-item `P + 1` if `P` was not in a list.
- **At the end of the document:**
  - The plan skips deleting the paragraph mark here, so [Markdown.cs](file:///C:/Projects/Woord/Woord/Ai/Markdown.cs#L52-L54) still sees `[del "Old"]` after `end` and **still leaves an empty line at the end of the document after Accept**. (Passing the final paragraph mark to `Delete` wouldn't help anyway: [Document.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/Api/Native/Document.cs#L1116-L1122) + [DeleteContentOperation.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentModel/DeleteContentOperation.cs#L116-L117) silently strip it.)

---

### Findings

1. **`BLOCKING`** — [2026-12-28-tracked-ai-edits.md](file:///C:/Projects/Woord/docs/plans/2026-12-28-tracked-ai-edits.md#L22-L23), [DocumentTools.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.cs#L258-L264), [Markdown.cs](file:///C:/Projects/Woord/Woord/Ai/Markdown.cs#L52-L55)
   - **Concrete input:**
     - Normal Para 0 `"Old"` followed by Heading 1 Para 1 `"Next"`, `replace_text("Old", "# New")` -> `DeleteContentOperation.cs:211` changes `"Next"` from Heading 1 to Normal (persists on Accept).
     - AI-inserted Para 0 `"Draft"` right before a table, `replace_text("Draft", "# New")` -> `Delete` physically removes Para 0, `Markdown.Insert` writes `# New` inside cell `(0, 0)`.
     - Original `"Old"` split by `insert_text("Added", after: "Old")` before a table or list, then `replace_text("Old", "# New")` -> physically deletes AI `\r\n` and calls `MergeParagraphWithNext` across the table/list boundary.
     - Single-paragraph document (or last paragraph of doc/cell) `"Old"`, `replace_text("Old", "# New")` -> plan skips paragraph-mark deletion, `InsertBlocks:52` sees `[del "Old"]`, sets `extra = 1`, and Accept still leaves an empty line.
   - **Fix:** Do not delete a paragraph mark before `InsertBlocks` if the mark was inserted by the current author or precedes a table/different list. When deleting a non-AI paragraph mark before a differently-styled paragraph that has no existing `ParagraphPropertiesChangeRevision`, save and restore the next paragraph's style right after `Delete` (per [TrackChangesDecoratorFactory.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentModel/TrackChanges/TrackChangesDecoratorFactory.cs#L229-L239), restoring the original style clears the spurious revision). For the last paragraph of the document or a cell, handle the trailing `[del "..."]` in `InsertBlocks` (and verify Accept and Reject both match expected styles/paragraphs; if a single-paragraph merge cannot preserve Reject style in DevExpress, document or test that exact tradeoff explicitly rather than leaving an unhandled empty line).
   - **Status:** `VERIFIED`

2. **`BLOCKING`** — [DocumentTools.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.cs#L86-L90) (plan: [2026-12-28-tracked-ai-edits.md](file:///C:/Projects/Woord/docs/plans/2026-12-28-tracked-ai-edits.md#L14))
   - **Concrete input:** User switches Review -> **All Markup**. Chat runs `replace_text("foo", "bar")`, then `replace_text("foo", "baz")` (or another `"foo"` exists live and chat runs `replace_text("foo", "baz")` without `all`). Because `VisibleTextFilters.GetRunVisibilityForAllMarkupMode` marks deleted runs visible, `editor.Document.FindAll` matches the deleted `"foo"`, editing inside deleted text or failing with a false duplicate count while `read_document` hides it.
   - **Fix:** Exclude deleted text from `Find`: either search against live text segments built with `Deleted(editor.Document)` (which also prevents matches spanning `[del "a"] + "b"`) or map matches while filtering out any range intersecting `Deleted(editor.Document)` and ensuring live matches adjacent to deletions are still found.
   - **Status:** `VERIFIED`

3. **`BLOCKING`** — [DocumentTools.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.cs#L255), [L272](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.cs#L272), [L277-L286](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.cs#L277-L286), [Markdown.cs](file:///C:/Projects/Woord/Woord/Ai/Markdown.cs#L44-L48)
   - **Concrete input:** Document `"Hello"`, `replace_text("Hello", "World\n")` (or `"Alpha Hello"`, `replace_text("Hello", "\n")`; or `[del "Old "]Live`, `replace_text("Live", "# Heading")` / `replace_text("Live", "\nNew")`). Because deleted runs remain in the paragraph, `position < paragraph.End - 1` / `position > paragraph.Start` evaluate `true` and insert an extra `\r\n`, leaving a spurious empty paragraph after Accept.
   - **Fix:** In `Break` and `Markdown.InsertBlocks:44`, test whether any *non-deleted* characters exist before/after `position` in that paragraph (using `Deleted(document)`) instead of raw `paragraph.Start` / `paragraph.End - 1`.
   - **Status:** `VERIFIED`

4. **`SHOULD-FIX`** — [DocumentTools.Charts.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.Charts.cs#L152-L156) (plan: [2026-12-28-tracked-ai-edits.md](file:///C:/Projects/Woord/docs/plans/2026-12-28-tracked-ai-edits.md#L21))
   - **Concrete input:** User (author `""`) or another reviewer inserts a chart with tracking on and attaches a comment or bookmark to it. With *Track Edits* on, chat calls `change_chart` (author `"Woord AI"`). Line 152 sees `RevisionType.Inserted` without checking `r.Author`, skips stripping comments/bookmarks from `other`, and `Delete` leaves the old chart crossed out with its comments/bookmarks — duplicating them on the new chart.
   - **Fix:** Check `(r.Author ?? "") == (effectiveAuthor ?? "")` where `effectiveAuthor` is `"Woord AI"` when `trackAiEdits()` is true and `editor.Options.Annotations.Author` otherwise.
   - **Status:** `VERIFIED`

5. **`SHOULD-FIX`** — [DocumentTools.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.cs#L288-L294) (plan: [2026-12-28-tracked-ai-edits.md](file:///C:/Projects/Woord/docs/plans/2026-12-28-tracked-ai-edits.md#L19-L20))
   - **Concrete input:** `Change` sets/restores `TrackChanges.Enabled` and `Options.Annotations.Author` outside `BeginUpdate`/`EndUpdate` or without `try/finally`, and either `change()` throws or a `ContentChanged`/`ModifiedChanged` handler runs during `EndUpdate()`. `TrackChanges.Enabled = true` can leak into subsequent user edits, `SaveTo`, or `TakeSnapshot` (`<w:trackRevisions/>` in `word/settings.xml`).
   - **Fix:** Inside `Change`, wrap `change()` in an inner `try/finally` *inside* `document.BeginUpdate()` / `document.EndUpdate()`, only touching `TrackChanges.Enabled` and `Options.Annotations.Author` when `trackAiEdits()` is true, and restoring both before `EndUpdate()` runs.
   - **Status:** `VERIFIED`

6. **`SHOULD-FIX`** — [DocumentTools.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.cs#L114-L120), [L172](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.cs#L172), [L216-L221](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.cs#L216-L221)
   - **Concrete input:** (a) Last paragraph is `[del "Old"]\r\n`, `insert_text("New", at_end: true)` or `insert_chart(..., at_end: true)` -> `paragraph.Range.Length > 1` splits the logically empty paragraph, leaving an extra empty paragraph after Accept. (b) `"\r\n"` + `[del "Old"]` + `"\r\n"`, `replace_text("\n\n", "\nNew\n")` -> `front`/`back` byte offsets slice into `[del "Old"]`.
   - **Fix:** In `OwnParagraph` and `InsertText`, check whether the paragraph contains any non-deleted text (via `Text(document, paragraph.Range, Deleted(document))`) instead of `Range.Length > 1`. In `ReplaceText`, only trim `front`/`back` by raw offset when `range.Length == old.Length` (or advance over live positions).
   - **Status:** `VERIFIED`

7. **`ACCEPTED-RISK`** — [DocumentTools.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.cs#L260-L271)
   - **Concrete input:** Paragraph `"a"` + `[del(OtherAuthor) "XXX"]` + `"b"`. In `SimpleMarkup`, `replace_text("ab", "cd")` deletes `[0..5)`; DevExpress's `MarkRunsAsDeleted` overwrites `OtherAuthor`'s `DeleteRevision` on `"XXX"` with `"Woord AI"`.
   - **Fix:** Low risk for single-user Woord; if multi-author deletion attribution must be preserved, split `Delete` calls around ranges already in `Deleted(document)`.
   - **Status:** `VERIFIED`

8. **`ACCEPTED-RISK`** — [DocumentTools.cs](file:///C:/Projects/Woord/Woord/Ai/DocumentTools.cs#L288-L294)
   - **Concrete input:** User unchecks *All Reviewers* on the Review tab (`Options.Annotations.ShowAllAuthors == false`) and runs a chat edit with *Track Edits* on. Because `"Woord AI"` is not in `VisibleAuthors`, the tracked edits are created hidden.
   - **Fix:** Acceptable for single-user Woord, or add `"Woord AI"` to `Options.Annotations.VisibleAuthors` when `!ShowAllAuthors`.
   - **Status:** `VERIFIED`

---

### 5. Assumptions the plan depends on vs. planned tests

| Assumption in [2026-12-28-tracked-ai-edits.md](file:///C:/Projects/Woord/docs/plans/2026-12-28-tracked-ai-edits.md) | Planned test in `## Tests` |
|---|---|
| `FindAll` skips deleted text regardless of Review display mode (line 14). *(False in `AllMarkup` — Finding 2.)* | **None exists** (tests run in default `SimpleMarkup`; none sets `DisplayForReviewMode.AllMarkup`). |
| Deleting a paragraph mark on block replacement leaves the following paragraph, table, and list undamaged (lines 22–23). *(False — Finding 1.)* | **None exists** for differently-styled next paragraph, paragraph before a table, between two tables, mixed original+AI `\r\n`, or AI-inserted paragraph replaced by blocks. |
| Skipping paragraph-mark deletion on the last paragraph of the document or of a cell still yields no empty line on Accept (lines 22–23, 35). *(False — Finding 1.)* | Partially covered by *"every kind of edit ... Accept gives the document of the same edit without tracking"* **only if** that test explicitly replaces the last paragraph of the document and the last paragraph of a table cell with blocks; neither case is named. |
| `Break`, `InsertBlocks`, `OwnParagraph`, `InsertText`, and `ReplaceText` `\n`-trimming stay accurate when deleted text remains in the paragraph (implicit — untouched in plan). *(False — Findings 3 & 6.)* | **None exists** for trailing/leading `\n` replacements, edits in paragraphs with existing leading/trailing deletions, or inserting into a deleted-only paragraph. |
| Deleting a tracked insertion behaves the same for all three authors (chat `"Woord AI"`, user, third author), including `change_chart` with comments/bookmarks (lines 21, 37). *(False — Findings 1 & 4.)* | *"A second edit of text that has a tracked change; `change_chart`"* does not specify all three authors or a user/other-authored chart with comments/bookmarks. |
| Restoring `TrackChanges.Enabled` prevents `<w:trackRevisions/>` from leaking into saved `.docx`/`.docm` files and recovery copies ([Autosave.cs](file:///C:/Projects/Woord/Woord/Autosave.cs), `TakeSnapshot`). | *"tracking and author are as before, also when the edit fails"* checks in-memory state after the call, **not** round-tripping through Save / `TakeSnapshot` or `EndUpdate` event timing. |
| Subdocument edits (`replace_selection`, `insert_text` at cursor in a header, footer, or text box) track under `"Woord AI"` and restore properly. *(Verified in DevExpress `PieceTable.ShouldTrackChanges`, untested in plan.)* | **None exists** for headers, footers, or text boxes. |
| `ShowAllAuthors == false` does not hide `"Woord AI"` edits (Finding 8). | **None exists.** |

BLOCKING: 3, SHOULD-FIX: 3, ACCEPTED-RISK: 2
