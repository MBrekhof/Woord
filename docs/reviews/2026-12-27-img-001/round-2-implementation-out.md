### 1. Earlier round findings (Round 1 -> Round 2)

1. **R1-F1 (Missing `ShowDialog(this)`, cancellation propagation, post-dialog disposed check):** **FIXED**
   - Evidence: [Form1.Ai.cs](file:///C:/Projects/woord/Woord/Form1.Ai.cs#L112-L117) passes `this` and `cancellation` to `ImageForm.Ask`; [ImageForm.cs](file:///C:/Projects/woord/Woord/Ai/ImageForm.cs#L171-L183) calls `form.ShowDialog(owner)` and wires `CloseWhen(cancellation)`; [DocumentTools.Images.cs](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Images.cs#L29-L33) checks `cancellation.ThrowIfCancellationRequested()` and `editor.IsDisposed || editor.ReadOnly || !editor.Enabled`.
   - Test: `ImageFormTests.Closes_when_the_chat_is_stopped_from_outside` ([ImageToolsTests.cs](file:///C:/Projects/woord/Woord.Tests/ImageToolsTests.cs#L277-L291)) is real (runs a real modal `ImageForm` on an STA thread with a 300 ms `CancellationTokenSource` and asserts `DialogResult.Cancel`). However, no test exercises `editor.IsDisposed` or `cancellation.ThrowIfCancellationRequested()` in `InsertImage`, and line 29 returns `"The user closed the window..."` before line 32 runs when `CloseWhen` closes the dialog (see Finding 5).
2. **R1-F2 (Caching `NativeParagraph` across `ShowDialog`):** **FIXED**
   - Evidence: [DocumentTools.Images.cs](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Images.cs#L27) discards the pre-dialog `Paragraph`; [DocumentTools.Images.cs](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Images.cs#L34) re-resolves `Place(...)` after the dialog.
   - Test: `ImageToolTests.Leaves_the_document_alone_without_a_picture` ([ImageToolsTests.cs](file:///C:/Projects/woord/Woord.Tests/ImageToolsTests.cs#L145-L149)) is real (mutates `editor.Document.Text` and `editor.ReadOnly` inside the window callback on a real `RichEditControl`).
3. **R1-F3 (`AiClient.Readable` key leak via `InnerException`, regex order, un-scrubbed messages):** **FIXED** (for the leak; new regex truncation regression in Finding 3)
   - Evidence: [AiClient.cs](file:///C:/Projects/woord/Woord/Ai/AiClient.cs#L67-L75) strips `Request: {` first, then extracts `"message"`, scrubs `key` when `key.Length >= 8`, and returns `new HttpRequestException(...)` with no `InnerException`; all callers pass `ApiKey` ([AiClient.cs](file:///C:/Projects/woord/Woord/Ai/AiClient.cs#L37), [AiClient.cs](file:///C:/Projects/woord/Woord/Ai/AiClient.cs#L57), [AiProfile.cs](file:///C:/Projects/woord/Woord/Ai/AiProfile.cs#L62), [ImageMaker.cs](file:///C:/Projects/woord/Woord/Ai/ImageMaker.cs#L63)).
   - Tests: `ImageMakerTests.Says_what_went_wrong_without_the_key` ([ImageMakerTests.cs](file:///C:/Projects/woord/Woord.Tests/ImageMakerTests.cs#L63-L86)) is real across OpenAI, xAI, and Google against `FakeModel`, using a 14-char key and asserting `error.ToString()` contains neither key nor `Bearer` (including a 400 JSON body echoing the key). By contrast, `AiClientTests.Never_shows_the_key` ([AiClientTests.cs](file:///C:/Projects/woord/Woord.Tests/AiClientTests.cs#L10), [AiClientTests.cs](file:///C:/Projects/woord/Woord.Tests/AiClientTests.cs#L77-L87)) uses `"key-123"` (7 chars < 8), so it only exercises `Request()` stripping and no-`InnerException` — **not** the `key.Length >= 8` scrub branch.
4. **R1-F4 (`ImageSettingsForm` omits password masking):** **FIXED**
   - Evidence: [ImageSettingsForm.cs](file:///C:/Projects/woord/Woord/Ai/ImageSettingsForm.cs#L31).
   - Test: `ImageFormTests.A_key_stays_with_its_provider` ([ImageToolsTests.cs](file:///C:/Projects/woord/Woord.Tests/ImageToolsTests.cs#L301)) asserts `UseSystemPasswordChar` on a real `ImageSettingsForm`.
5. **R1-F5 (No exception boundary in `insert_image` under `IncludeDetailedErrors = true`; missing/invalid `ImageProfile` refusal):** **FIXED**
   - Evidence: `ImageException` ([ImageMaker.cs](file:///C:/Projects/woord/Woord/Ai/ImageMaker.cs#L14)), thrown in [Form1.Ai.cs](file:///C:/Projects/woord/Woord/Form1.Ai.cs#L115-L116) and caught separately from unexpected exceptions in [DocumentTools.Images.cs](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Images.cs#L38-L39).
   - Test: `ImageToolTests.Leaves_the_document_alone_without_a_picture` ([ImageToolsTests.cs](file:///C:/Projects/woord/Woord.Tests/ImageToolsTests.cs#L140-L143)) is real for `InsertImage`'s boundary (`ImageException` vs `InvalidOperationException("Bearer key-123")`); `Form1.MakeImage` itself is not unit-tested.
6. **R1-F6 (2,000-char `OneLine` description hides unseen tail text):** **FIXED**
   - Evidence: Multi-line word-wrapped `MemoEdit` with vertical scrollbar and live character count caption in [ImageForm.cs](file:///C:/Projects/woord/Woord/Ai/ImageForm.cs#L16), [ImageForm.cs](file:///C:/Projects/woord/Woord/Ai/ImageForm.cs#L46-L48), [ImageForm.cs](file:///C:/Projects/woord/Woord/Ai/ImageForm.cs#L72), [ImageForm.cs](file:///C:/Projects/woord/Woord/Ai/ImageForm.cs#L103).
   - Test: `ImageFormTests.Sends_nothing_before_make_and_then_what_is_in_the_box` ([ImageToolsTests.cs](file:///C:/Projects/woord/Woord.Tests/ImageToolsTests.cs#L199-L204)) checks `OneLine` unmasking and caret at 0, but does not assert `caption.Text` or scrollbar settings.
7. **R1-F7 (`ImageForm` edit-during-Make, Stop -> Again -> late #1, stray key on open):** **FIXED**
   - Evidence: [ImageForm.cs](file:///C:/Projects/woord/Woord/Ai/ImageForm.cs#L83-L89) (`Start()` on `Enter` and `Shown`), [ImageForm.cs](file:///C:/Projects/woord/Woord/Ai/ImageForm.cs#L107) (captures `(text, form)` before `await`), [ImageForm.cs](file:///C:/Projects/woord/Woord/Ai/ImageForm.cs#L113-L133) (per-request `CancellationTokenSource` identity check before mutating UI or calling `Ready()`).
   - Tests: `Sends_nothing_before_make_and_then_what_is_in_the_box` ([ImageToolsTests.cs](file:///C:/Projects/woord/Woord.Tests/ImageToolsTests.cs#L215-L220)) and `A_late_answer_after_stop_changes_nothing` ([ImageToolsTests.cs](file:///C:/Projects/woord/Woord.Tests/ImageToolsTests.cs#L240-L255)) are real UI tests that exercise both exact race paths.
8. **R1-F8 (`HttpClient` 600s timeout mistaken for user `Stop`):** **FIXED** (untested)
   - Evidence: [ImageMaker.cs](file:///C:/Projects/woord/Woord/Ai/ImageMaker.cs#L61-L62).
   - Test: `ImageMakerTests.Stops_when_asked` ([ImageMakerTests.cs](file:///C:/Projects/woord/Woord.Tests/ImageMakerTests.cs#L98-L106)) only tests user cancellation, not a non-user timeout.
9. **R1-F9 (`gemini-3-pro-image` refused by `IsNativeImageModel`):** **OBSOLETE / FIXED**
   - Evidence: Measured in Round 1 decisions (`IsNativeImageModel` accepts `gemini-3-pro-image`), and `ImageMakerTests.Knows_which_models_it_can_use` ([ImageMakerTests.cs](file:///C:/Projects/woord/Woord.Tests/ImageMakerTests.cs#L108-L118)) is a real test that runs `ImageMaker.Problem` over every `(provider, model)` in `ImageMaker.Models`.
10. **R1-F10 (Shared `Place` / `OwnParagraph` / `TextWidth` breaking charts):** **FIXED**
    - Evidence: [DocumentTools.cs](file:///C:/Projects/woord/Woord/Ai/DocumentTools.cs#L108-L142), [DocumentTools.Charts.cs](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Charts.cs#L118-L135), [DocumentTools.Images.cs](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Images.cs#L50).
    - Test: `ChartToolsTests.Goes_where_it_is_asked` and `Fits_the_text` ([ChartToolsTests.cs](file:///C:/Projects/woord/Woord.Tests/ChartToolsTests.cs#L256-L302)) exercise the exact chart paths and error strings.

---

### 2. `AiClient.Readable`

- **Pattern truncation (Finding 3 below):** `Request()` (`\s*\bRequest: \{.*`, `Singleline`) runs before `Message()`, so any error text containing `Bad Request: {` or `Invalid Request: {` loses everything from `Request: {` onward — discarding the JSON `"message"` and leaving garbled text like `"400 Bad"`.
- **Exception type:** Previously `Readable` returned `e` itself when there was no JSON `"message"` and `e.Message` was non-empty; now it always returns `new HttpRequestException(...)`.
  - `ChatPanel.cs:152`, `AiSettingsForm.cs:165`, `ImageForm.cs:128`, and DevExpress `AIRequestControl.cs:168` all catch `Exception` and display only `ex.Message`.
  - DevExpress `ChatAIExtensionBase.cs:85` checks `e is not OperationCanceledException` only for a registered `IAIExceptionHandler` (Woord registers none).
  - DevExpress `AIOverlayForm.cs:103` (`ExpectCancelation`) checks `if (ex is TaskCanceledException)` to close silently. User cancellation is unaffected because `AiClient.cs:37, 57` has `when (!cancellationToken.IsCancellationRequested)`. A non-user `HttpClient` timeout (`TaskCanceledException` with `!IsCancellationRequested`) previously closed the overlay silently and now becomes `HttpRequestException`, displaying the timeout message instead (not a regression).
- **Missing `InnerException`:** Previously attached on JSON errors or preserved when returning `e`; now always `null`. None of Woord's UI callers or DevExpress's WinForms AI controls display `InnerException.Message` (they only show `ex.Message`), so no user-facing error detail is lost except in external diagnostics/logs when an outer exception only carries a generic wrapper message.

#### Finding 3 — SHOULD-FIX — `AiClient.Readable`'s `Request()` regex truncates errors containing `Bad Request: {`
- **Where:** [AiClient.cs](file:///C:/Projects/woord/Woord/Ai/AiClient.cs#L69-L75)
- **Concrete input:** An error whose `e.Message` contains `400 Bad Request: {"error":{"message":"Invalid model"}} Request: {"Headers":...}` (or a custom/proxy server message with `Bad Request: {` / `Invalid Request: {`). `Request().Replace(e.Message, "")` matches ` Request: {` inside `Bad Request: {`, cutting `text` down to `"400 Bad"` before `Message()` can extract `"Invalid model"`.
- **Fix:** Prevent `Request()` from matching phrases like `Bad Request: {` (e.g., match LLMTornado's serialized request object structure or exclude `(?<!\bBad )` / anchor to the separator LLMTornado emits after the response body), while keeping key scrubbing after extraction. Also use an >= 8-char key in [AiClientTests.cs](file:///C:/Projects/woord/Woord.Tests/AiClientTests.cs#L10) (or a dedicated test) so `key.Length >= 8` is exercised for chat errors too.
- **Status:** VERIFIED.

---

### 3. `ImageForm` state transitions

Walked through all transitions in [ImageForm.cs](file:///C:/Projects/woord/Woord/Ai/ImageForm.cs#L54-L184):
- **Initial -> empty Make:** Refuses with error status, sends nothing, buttons stay `("Make", false)`.
- **Make -> edit description/shape during flight -> finish:** `(text, form)` are captured before `await` (line 107), so `made` pairs the returned bytes with the sent description.
- **Make (success) -> Again (error):** `old` is only disposed after `ImageMaker.Load(data)` succeeds (lines 121-123); on error, `made` and `picture.Image` stay as the previous picture and `Ready()` restores `("Again", true)`.
- **Make -> Stop -> Again -> late answer/error from #1:** `Stop()` sets `running = null` via `Ready()` before `cancellation?.Cancel()`; #1 checks `if (IsDisposed || running != cancellation) return;` in both `try` and `catch` (lines 120, 129), bypassing `Ready()` (line 132) and disposing only its own `CancellationTokenSource`.
- **Closing during Make (Cancel / Esc / X):** `OnFormClosed` clears `running` and cancels it (lines 158-160); late completion returns early before touching any control.
- **Disposal:** `Dispose(bool)` disposes `picture.Image` before `base.Dispose(disposing)` (line 166); verified in DevExpress [PictureEdit.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraEditors/DevExpress.XtraEditors/PictureEdit.cs#L1214-L1231) that `PictureEdit.Dispose` does not paint or read `EditValue` when `AllowDisposeImage` is `false` (the default).
- **External cancellation (`CloseWhen`):** Under `ShowDialog(owner)`, `FormClosed` disposes the `CancellationTokenRegistration` (synchronously waiting for any in-flight callback) before `using var form` destroys the handle. No wrong button, wrong picture, unhandled `async void` exception, or disposed-object use found inside `ImageForm` itself. (See Finding 5 for `DocumentTools.Images.cs` returning `"The user closed..."` instead of throwing `OperationCanceledException` when `CloseWhen` closes the dialog.)

---

### 4. `DocumentTools.Images.cs` — post-window exceptions, Undo, and page/section sizing

- **Exceptions before `Change(...)`** (`cancellation`, `Place`, `ImageMaker.Load`, `other.Document.Shapes.InsertPicture`, setting `shape` properties): document and Undo are untouched.
- **Exceptions inside `Change(...)`:** `OwnParagraph` mutates `editor.Document` before `InsertDocumentContent` runs, and `BeginUpdate`/`EndUpdate` does not roll back (Finding 5).
- **Even on success:** `other` has the default DevExpress `OfficeTheme`, which `InsertDocumentContent` copies over the target document's `OfficeTheme` outside Undo (Finding 1).
- **Landscape pages:** Swapped `Width` and `Height` in DevExpress `NativeSectionPage` produce the wrong picture dimensions (Finding 4).
- **Sections with another size:** `document.GetSection(paragraph.Range.Start)` picks the target paragraph's section and `OwnParagraph` inserts `\r\n` before any section break, so portrait sections with other paper sizes/margins are sized to that section (failing only if landscape or uniform multi-column — Finding 4 — or if a macro changed `editor.Document.Unit` away from `DocumentUnit.Document`).
- **Empty document:** `Place` returns `Paragraphs[0]` (`Range.Length == 1`), `OwnParagraph` reuses paragraph 0 without inserting a blank line, and `DocumentRangeContentInserter` sets `SuppressCopySectionProperties = true` ([Document.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/Api/Native/Document.cs#L3196-L3211), [CopySectionOperation.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/DocumentModel/CopySectionOperation.cs#L1607)), so the empty document's page size/margins are preserved — only its `OfficeTheme` is overwritten (Finding 1).

#### Finding 1 — BLOCKING — Inserting a picture overwrites the document's `OfficeTheme` outside Undo
- **Where:** [DocumentTools.Images.cs](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Images.cs#L52-L58), verified in DevExpress [Document.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/Api/Native/Document.cs#L3133) and [OfficeTheme.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.Office/DevExpress.Office.Core/DrawingML/SharedStyleSheet/Theme/OfficeTheme.cs#L153-L158)
- **Concrete input:** Open a `.docx` with a custom Office theme (custom theme colors, theme fonts, or chart palette) and insert a picture via `insert_image`. Unlike [DocumentTools.Charts.cs](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Charts.cs#L120), `other` is a blank `RichEditDocumentServer` with the default theme. `document.InsertDocumentContent(..., shape.Range)` unconditionally executes `pieceTable.DocumentModel.OfficeTheme.CopyFrom(documentModel.OfficeTheme)`, mutating `Name`, `Colors`, `FontScheme`, and `FormatScheme` directly with no Undo history entry. Pressing Undo removes the picture but leaves the document's theme permanently overwritten.
- **Fix:** Copy the target document's theme into `other` via `other.LoadDocument(document.GetOpenXmlBytes(document.CreateRange(paragraph.Range.End.ToInt() - 1, 1)), DocumentFormat.OpenXml)` (as [DocumentTools.Charts.cs](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Charts.cs#L120) does) and set `other.Document.Unit = document.Unit`, or insert the picture directly on `document` inside `Change` after `ImageMaker.Load(made.Data)` validates the bytes.
- **Status:** VERIFIED.

#### Finding 4 — SHOULD-FIX — Picture size is wrong on landscape pages and Ribbon uniform multi-column sections
- **Where:** [DocumentTools.Images.cs](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Images.cs#L48-L50) and [DocumentTools.cs](file:///C:/Projects/woord/Woord/Ai/DocumentTools.cs#L137-L142), verified in DevExpress [Section.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/Api/Native/Section.cs#L1077-L1114) and [Section.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/Api/Native/Section.cs#L1236-L1255)
- **Concrete input:**
  1. **Landscape page** (e.g. Letter Landscape, 11" x 8.5" = 3300 x 2550 doc units, 1" = 300 margins -> actual usable area 2700 x 1950, half-height = 975): In DevExpress, `NativeSectionPage.Width` returns `ActualHeight` (2550) when `Landscape == true` and `NativeSectionPage.Height` returns `ActualWidth` (3300). `DocumentTools.Images.cs:49` therefore computes `width = 1950` (28% too narrow) and `height = 1350` (38% too tall — 69% of page text height instead of 50%). A 1024x1536 portrait picture is inserted at 900x1350 instead of 650x975; a 1536x1024 landscape picture is inserted at 1950x1300 instead of 1462.5x975.
  2. **Uniform multi-column section** (e.g. Ribbon -> Page Layout -> Columns -> Two, where `EqualWidthColumns == true`): DevExpress's `NativeSectionColumns.GetColumns()` calls `CreateUniformColumns(Page, space, count)`, computing `(page.Width - space * (count - 1)) / count` **without subtracting margins** (and using portrait `page.Width` on landscape pages). On Letter portrait with 1" margins and 2 columns (space 150), it returns 1200 instead of 900 (33% wider than the column). `ImageToolsTests:83-85` missed this because assigning `column.Width = 600` flipped `EqualWidthColumns` to `false`.
- **Fix:** Compute `(pageWidth, pageHeight) = section.Page.Landscape ? (section.Page.Height, section.Page.Width) : (section.Page.Width, section.Page.Height)` for both `TextWidth` and half-page height; for multi-column sections, also cap/compute uniform column width from `pageWidth - margins.Left - margins.Right - totalSpacing` divided by `columns.Count`. Add tests for `section.Page.Landscape = true` and uniform columns.
- **Status:** VERIFIED.

#### Finding 5 — SHOULD-FIX — Partial document/Undo mutation on failure inside `Change`, and cancelled close returns "user closed"
- **Where:** [DocumentTools.Images.cs](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Images.cs#L29-L32), [DocumentTools.Images.cs](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Images.cs#L39), [DocumentTools.Images.cs](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Images.cs#L58)
- **Concrete input:**
  1. If `OwnParagraph(paragraph)` succeeds (inserting `\r\n`, removing numbering, clearing heading/line spacing) and `document.InsertDocumentContent(...)` then throws, `Change`'s `finally { document.EndUpdate(); }` commits the partial paragraph edits, sets `Modified = true`, and adds an Undo entry — while line 39 reports `"Error: that did not work (...). The document has not changed."`.
  2. When `CloseWhen` closes `ImageForm` because `cancellation` fired from outside, `image!(...)` returns `null`, so line 29 returns `"The user closed the window without a picture..."` before line 32 runs `cancellation.ThrowIfCancellationRequested()`.
- **Fix:** Run `cancellation.ThrowIfCancellationRequested();` immediately after `var made = image!(description, form, cancellation);` before checking `made == null`. Inside `Change`, if the action throws after mutating the document, roll back (e.g. undo the aborted update if an undo step was added) or only report `"The document has not changed."` when no mutation started.
- **Status:** VERIFIED.

---

### 5. Charts (`Place`, `OwnParagraph`, `TextWidth`)

Verified line-by-line against [round-2.diff](file:///C:/Projects/woord/docs/reviews/2026-12-27-img-001/round-2.diff) and [DocumentTools.Charts.cs](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Charts.cs#L118-L135):
- `Place(after, atEnd, "a chart", out var problem)` preserves the exact lookup order, `EndUpdateDocument` call, and error text (including casing).
- `TextWidth(paragraph)` is verbatim identical to the extracted chart expression, and `DocumentTools.Charts.cs:127` retains shrink-only sizing.
- `OwnParagraph(paragraph)` runs inside `Change(document, () => ...)` in the exact same sequence and returns the target paragraph so `place = own.ToInt()` computes the same chart number.
- `Charts()` ([DocumentTools.Charts.cs](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Charts.cs#L19)) filters `s.Type == ShapeType.Chart`, so inserted pictures do not affect chart numbering.
- **Result:** Charts behave **identically** to before.

---

### 6. `ImageSettingsForm` and `Form1`

- **Can a key go to another provider?** **Yes** — when an existing `settings.ImageProfile` has a `Provider` not in `ImageMaker.Models` (Finding 2 below). Normal switching among Google, OpenAI, and xAI inside `ImageSettingsForm` replaces `key.Text` via `ShowProvider()` ([ImageSettingsForm.cs](file:///C:/Projects/woord/Woord/Ai/ImageSettingsForm.cs#L70-L77)) and never carries a key across providers.
- **Can a setting of another window be lost?** **No.** `ShowImageSettings` ([Form1.Ai.cs](file:///C:/Projects/woord/Woord/Form1.Ai.cs#L105-L110)) calls `ReloadSettings()` before opening and `SaveSettings(s => s.ImageProfile = form.Profile)` on OK, which runs inside `AppSettings.Update` ([AppSettings.cs](file:///C:/Projects/woord/Woord/AppSettings.cs#L77-L84)) under the cross-process `Local\Woord.Settings` mutex, reloading disk settings and modifying only `ImageProfile`. Likewise, all other writers (`ShowAiSettings`, `ShowMcpSettings`, `modelChoice`, `SelectMergeData`, `MergeToFiles`, `Program.Main`) use `AppSettings.Update`, preserving `ImageProfile`.

#### Finding 2 — BLOCKING — `ImageSettingsForm` loads an unsupported provider's API key into Google's masked key field
- **Where:** [ImageSettingsForm.cs](file:///C:/Projects/woord/Woord/Ai/ImageSettingsForm.cs#L65-L66)
- **Concrete input:** `settings.json` contains an `ImageProfile` with a provider not in `ImageMaker.Models` (e.g., manually edited to `Anthropic`, or a provider later removed) and a real `ApiKey` (`"sk-ant-..."`). `Array.FindIndex` returns `-1`; `Math.Max(0, -1)` selects index `0` (**Google**); line 66 checks `if (current != null)` instead of checking that the provider matched, putting Anthropic's key into Google's password-masked `key` box. The user cannot see the wrong key; choosing a Google model and clicking OK saves and sends Anthropic's key to Google.
- **Fix:**
  ```csharp
  var index = Array.FindIndex(ImageMaker.Models, m => m.Provider == current?.Provider);
  provider.SelectedIndex = Math.Max(0, index);
  if (index >= 0) (key.Text, model.Text) = (current!.ApiKey, current.Model);
  ```
- **Status:** VERIFIED.

---

### 7. Assumptions the change depends on

1. **Real providers (Google, OpenAI, xAI) accept the exact request parameters emitted by LLMTornado 3.8.87 for the listed models — notably `output_format: "jpeg"` on OpenAI `gpt-image-2.6-*` / `2.5-*` (`LlmTornado.xml:47457` documents `gpt-image-1` only) — and return PNG or JPEG bytes decodable by `System.Drawing.Image.FromStream` (not WebP).** — **Test:** none exists (only synthetic `FakeModel` responses are tested; live provider testing is deferred until a key is available).
2. **`ImageMaker.MakeAsync` converts an `HttpClient` 600 s timeout (`TaskCanceledException` with `!cancellation.IsCancellationRequested`) into `HttpRequestException("The provider took too long to answer.")`.** — **Test:** none exists (`ImageMakerTests.Stops_when_asked` only tests user-requested cancellation).
3. **`AiClient.Readable` only strips LLMTornado's request block and never encounters a server/proxy status phrase like `Bad Request: {` earlier in `e.Message`, nor an echoed key shorter than 8 characters or URL-encoded.** — **Test:** none exists (`AiClientTests.Never_shows_the_key` uses 7-char `"key-123"` with 502 HTML; `ImageMakerTests.Says_what_went_wrong_without_the_key` tests an unencoded 14-char key).
4. **`.NET 10 Control.InvokeAsync` in `DocumentTools.OnUiThread` does not time out or misbehave while `InsertImage` holds `ImageForm.ShowDialog(this)` open for several minutes.** — **Test:** none exists (`ImageToolsTests` substitutes an immediate callback; `ImageFormTests` does not invoke through `Control.InvokeAsync`).
5. **`editor.Document.Unit` is always `DocumentUnit.Document` (matching `new RichEditDocumentServer().Document.Unit`) when `DocumentTools.Images.cs` sets `shape.Size` on `other`.** — **Test:** none exists (no user macro changing `Document.Unit` is tested with `insert_image`).
6. **`document.InsertDocumentContent` and `OwnParagraph` never throw inside `Change(...)` once `ImageMaker.Load` and `other.Document.Shapes.InsertPicture` have succeeded.** — **Test:** none exists (`ImageToolsTests.Leaves_the_document_alone_without_a_picture` only triggers failure before `Change`).
7. **No stray keystroke replaces `ImageForm.description` between window activation and `Shown`, and DevExpress `MemoEdit` stays in standard mode (where `TextEditWorkingStrategy.InnerEditorOnEnter` does not select all after `description.Enter`).** — **Test:** none exists (`ImageFormTests` checks selection only after `Shown` + 50 ms delay).

BLOCKING: 2, SHOULD-FIX: 3, ACCEPTED-RISK: 0
