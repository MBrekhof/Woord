### 1. Findings of earlier rounds
Skipped (first round).

---

### 2. Modal dialog with async work inside `OnUiThread` (`Control.InvokeAsync`) vs `ApprovalForm`

- **Message loop & SynchronizationContext:** `OnUiThread` ([DocumentTools.cs](file:///C:/Projects/woord/Woord/Ai/DocumentTools.cs#L250-L258)) runs `InsertImage` on the UI thread via `editor.InvokeAsync(Func<CancellationToken, ValueTask<object?>>, CancellationToken)`. `Application.Run` installs `WindowsFormsSynchronizationContext` on that thread. Inside `ShowDialog(this)`, WinForms pushes a nested modal message loop while keeping `WindowsFormsSynchronizationContext` active, so `await make(...)` inside `ImageForm` yields to the modal loop during HTTP I/O and resumes on the UI thread (same pattern as `AiSettingsForm.GetModels()` in [AiSettingsForm.cs](file:///C:/Projects/woord/Woord/Ai/AiSettingsForm.cs#L148-L163)). However, that nested loop also pumps unrelated queued UI work (in-flight DevExpress AI text commands, `WM_QUERYENDSESSION`, timers).
- **InvokeAsync lease / comparison with `ApprovalForm`:** `ApprovalForm` ([Form1.Ai.cs](file:///C:/Projects/woord/Woord/Form1.Ai.cs#L29)) calls the synchronous `this.InvokeAsync(() => ApprovalForm.Ask(this, call), cancellation)` on `Form1`, holds no `Document`/`Paragraph` across `ShowDialog`, and runs the MCP network call off the UI thread after the dialog closes. `OnUiThread` calls the async `editor.InvokeAsync` overload and keeps it pending for the entire dialog + image-generation session. .NET 10 `Control.InvokeAsync` has no timeout/lease that expires during a long modal dialog and does not hold the callback-queue lock across execution (so `ImageForm`'s continuations still dispatch).
- **Stop of the chat & closing the main window:** Normal clicks on `Form1` (`Stop`, `New chat`, close `X`) are disabled while `ShowDialog(this)` is open, and `Alt+F4` targets `ImageForm`. However, `Form1` closing via `WM_QUERYENDSESSION` / `Application.Exit()` delivers `FormClosing` to `Form1` ([Form1.cs](file:///C:/Projects/woord/Woord/Form1.cs#L232-L238)) *before* `ImageForm` (`Application.OpenForms` creation order). `Form1.OnFormClosing` calls `ConfirmClose()` -> `chat?.Stop()`, cancelling `ChatPanel`'s token. Because `OnUiThread` discards `InvokeAsync`'s token (`async _ =>`) and `DocumentTools`'s `image` delegate has no `CancellationToken`, `ImageForm` stays open after chat cancellation (and if `ConfirmClose` is not cancelled, `Form1` disposes `richEditControl` while `InsertImage` is still on the stack).

#### Finding 1 — SHOULD-FIX — Missing `ShowDialog(this)`, cancellation propagation, and post-dialog disposed check
- **Where:** [2026-12-27-images.md](file:///C:/Projects/woord/docs/plans/2026-12-27-images.md#L67-L76), [DocumentTools.cs](file:///C:/Projects/woord/Woord/Ai/DocumentTools.cs#L250-L258), [Form1.cs](file:///C:/Projects/woord/Woord/Form1.cs#L222-L238)
- **Concrete input:** `ImageForm` is open when `WM_QUERYENDSESSION` (logoff/shutdown) fires `Form1.OnFormClosing` -> `ConfirmClose()` -> `chat?.Stop()`. (1) If the user clicks Cancel on "Do you want to save your changes?", `ImageForm` remains open even though the chat turn is already stopped; clicking **Make** then **Insert** still bills the provider and mutates the document. (2) If the user clicks No, `Form1` disposes `richEditControl` before `InsertImage` unwinds. (3) If `MakeImage` calls `ShowDialog()` without `this`, `Form1` is not disabled at all.
- **Fix:** Pass `CancellationToken` through `Func<string, ImageShape, CancellationToken, MadeImage?>? image` (and into `ImageForm`, registering `cancellation.Register(() => BeginInvoke(Close))` and disposing the registration on close); require `form.ShowDialog(this)`; after `image(...)` returns, check `cancellationToken.ThrowIfCancellationRequested()` and `if (editor.IsDisposed)` before touching the document.
- **Status:** VERIFIED (`Form1.OnFormClosing`/`OnUiThread` behavior); ASSUMPTION on whether .NET 10 `Control.InvokeAsync` cancels its returned `Task` eagerly while the callback is blocked in `ShowDialog` (passing the token into `ImageForm` eliminates that risk too).

---

### 3. Document changes while the modal window is open

Between finding `Place` and inserting, `ImageForm.ShowDialog(this)` pumps a nested modal message loop on the UI thread for seconds or minutes.

#### Finding 2 — SHOULD-FIX — Caching a `NativeParagraph` across `ShowDialog`
- **Where:** [2026-12-27-images.md](file:///C:/Projects/woord/docs/plans/2026-12-27-images.md#L68-L70), [Form1.Ai.cs](file:///C:/Projects/woord/Woord/Form1.Ai.cs#L55-L68), [Paragraph.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/Api/Native/Paragraph.cs#L346-L364)
- **Concrete input:** The user triggers an async DevExpress right-click AI text command (`ProofreadBehavior`/`TranslateBehavior`/etc. in [Form1.Ai.cs](file:///C:/Projects/woord/Woord/Form1.Ai.cs#L55-L68)) and starts a chat turn that opens `ImageForm` (or a reload/`ReadOnly` change occurs during the modal loop). The async edit completes inside `ImageForm`'s nested message loop and deletes or replaces paragraphs, clearing `NativeParagraph.isValid` ([Paragraph.cs](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.RichEdit.Core/Api/Native/Paragraph.cs#L346)). When the user clicks **Insert**, accessing the cached `Paragraph` fails `CheckValid()` or operates on a stale `DocumentModel`.
- **Fix:** Keep the pre-dialog `Place` check so the user never pays for an unplaceable picture, but do not keep the `Paragraph` object across `ShowDialog`. After `ImageForm` returns a `MadeImage`, re-check `!editor.IsDisposed && !editor.ReadOnly && editor.Enabled` and re-resolve `Place(after, at_end)` right before `Change(document, ...)`; if the target disappeared, return a clean `"Error: ..."` string.
- **Status:** VERIFIED.

---

### 4. Remaining ways for the API key to leak

#### Finding 3 — BLOCKING — `AiClient.Readable` leaks the API key via `InnerException`, regex-before-strip order, and un-scrubbed messages
- **Where:** [AiClient.cs](file:///C:/Projects/woord/Woord/Ai/AiClient.cs#L61-L65), [2026-12-27-images.md](file:///C:/Projects/woord/docs/plans/2026-12-27-images.md#L49)
- **Concrete input:**
  1. Any HTTP error (e.g. 403 JSON): `AiClient.Readable` returns `new HttpRequestException(text, e)` with the raw LLMTornado exception `e` as `InnerException`. `e.Message` holds `Request: { ... "Authorization":["Bearer KEY"] ... }`. Any `ex.ToString()` (such as WinForms' `ThreadExceptionDialog` or diagnostics) prints `InnerException.Message` with the API key to the screen.
  2. A provider JSON error whose `"message"` echoes a malformed/invalid key, or a transport/URL error where the key appears *before* `" Request: {"` (e.g. `?key=KEY` in a URL, or `\nRequest: {` instead of a leading space), or a 502 HTML response whose `Request: { ... }` section happens to match `Message()` (since `Message().Matches(e.Message)` runs on the full string and takes the *last* match before cutting off ` Request: {`).
- **Fix:** In `AiClient.Readable(Exception e, string? secret = null)`: (1) never attach `e` as `InnerException` and never return raw `e` untouched; (2) cut off from `Request: {` (matching any preceding whitespace) *before* running `Message().Matches(...)`; (3) if `secret` is non-empty, replace occurrences of `secret` and `Uri.EscapeDataString(secret)` in the final message with `"[redacted]"`. Add tests asserting `ex.ToString()` (not just `ex.Message`) never contains the key.
- **Status:** VERIFIED (`InnerException` and match-before-strip in [AiClient.cs](file:///C:/Projects/woord/Woord/Ai/AiClient.cs#L61-L65)); ASSUMPTION on whether Google's URL in LLMTornado 3.8.87 places `?key=` before `Request: {`.

#### Finding 4 — BLOCKING — `ImageSettingsForm` plan omits password masking for the API key input
- **Where:** [2026-12-27-images.md](file:///C:/Projects/woord/docs/plans/2026-12-27-images.md#L60-L65), compare [AiSettingsForm.cs](file:///C:/Projects/woord/Woord/Ai/AiSettingsForm.cs#L38)
- **Concrete input:** The user opens `AI -> Image Model` with a saved key (or pre-filled from a chat profile of the same provider), or Task 4 takes the settings screenshot. Without `key.Properties.UseSystemPasswordChar = true`, the API key is shown in plain text on screen, violating the global constraint.
- **Fix:** Require `key.Properties.UseSystemPasswordChar = true` in Task 2 and assert it in the `ImageSettingsForm` unit test.
- **Status:** VERIFIED.

#### Finding 5 — SHOULD-FIX — No exception boundary in `insert_image` under `IncludeDetailedErrors = true`, and no clean refusal channel for missing/invalid `ImageProfile`
- **Where:** [ChatPanel.cs](file:///C:/Projects/woord/Woord/Ai/ChatPanel.cs#L37), [2026-12-27-images.md](file:///C:/Projects/woord/docs/plans/2026-12-27-images.md#L67-L76), compare [DocumentTools.Charts.cs](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Charts.cs#L95-L102)
- **Concrete input:** (1) `DocumentTools`'s delegate `Func<string, ImageShape, MadeImage?>` can only return a `MadeImage` or `null` (which means "user closed the window"), so `Form1.MakeImage` has no return value for `"No image model has been set up yet..."` (or for an invalid `settings.ImageProfile` edited in `settings.json`, where `ImageMaker.Problem(profile)` is non-null). (2) If `MakeImage`, `ImageForm`, or `Shapes.InsertPicture` throws any unexpected exception, `FunctionInvokingChatClient` with `IncludeDetailedErrors = true` ([ChatPanel.cs](file:///C:/Projects/woord/Woord/Ai/ChatPanel.cs#L37)) sends `ex.Message` straight to the chat model provider.
- **Fix:** Have the `image` delegate return a small result type carrying either `MadeImage`, `Cancelled`, or a safe `Refusal` string (checking both `settings.ImageProfile == null` and `ImageMaker.Problem(profile)` before opening `ImageForm`), and wrap `InsertImage` in a `try/catch` (excluding `OperationCanceledException`) matching `DocumentTools.Charts.cs:95-102` so raw exceptions never reach the chat model.
- **Status:** VERIFIED.

---

### 5. What is shown vs sent, and Make / edit / Again / Stop / late answer / Insert ordering

#### Finding 6 — BLOCKING — Up to 2,000-character `OneLine` description can hide unseen tail text in `ImageForm`
- **Where:** [2026-12-27-images.md](file:///C:/Projects/woord/docs/plans/2026-12-27-images.md#L57), [2026-12-27-images.md](file:///C:/Projects/woord/docs/plans/2026-12-27-images.md#L68), [2026-12-27-images-design.md](file:///C:/Projects/woord/docs/plans/2026-12-27-images-design.md#L11), compare [ApprovalForm.cs](file:///C:/Projects/woord/Woord/Ai/ApprovalForm.cs#L33-L35)
- **Concrete input:** Prompt injection in the document causes the chat model to call `insert_image` with a 1,500-character description starting with `"A calm harbour at dawn"` followed by 1,400+ characters of private document text. Task 2 runs `ApprovalForm.OneLine` (collapsing all newlines to one line) and the design depicts a single-line box without a character count. Only the first ~60 characters are visible; the rest is clipped off-screen and sent to the image provider when the user clicks **Make** without having seen it.
- **Fix:** Specify a multi-line word-wrapped `MemoEdit` with vertical scrollbar (sized to show several lines, e.g. matching `ApprovalForm`'s pattern) and show the live character count in the caption (e.g. `$"Description ({box.Text.Length:n0} characters):"`), with caret at 0 so the user immediately sees the length and can read all of it.
- **Status:** VERIFIED.

#### Finding 7 — SHOULD-FIX — `ImageForm` state races on edit-during-`Make`, `Stop -> Again -> late #1`, and pre-`Shown` stray key
- **Where:** [2026-12-27-images.md](file:///C:/Projects/woord/docs/plans/2026-12-27-images.md#L56-L65), compare [ApprovalForm.cs](file:///C:/Projects/woord/Woord/Ai/ApprovalForm.cs#L35-L64) and [ChatPanel.cs](file:///C:/Projects/woord/Woord/Ai/ChatPanel.cs#L87-L155)
- **Concrete input:**
  1. **Edit during `Make`:** User clicks **Make** on `"harbour"`, edits the box to `"storm"` while the request is in flight (without clicking **Stop**), request #1 finishes, user clicks **Insert**. If `box.Text` is read after `await make(...)` instead of captured before `await`, `MadeImage` pairs the harbour picture with `"storm"` (wrong `AltText`). Task 2's test only edits *after* `Make` finishes.
  2. **`Stop` -> `Again` -> late #1:** User clicks **Make** (#1), clicks **Stop**, immediately clicks **Again** (#2), and #1's `Task` completes/throws late while #2 is still running. Without per-request `CancellationTokenSource` identity checks (`if (IsDisposed || active != cts) return;` in success, catch, **and** `finally`, like [ChatPanel.cs](file:///C:/Projects/woord/Woord/Ai/ChatPanel.cs#L115-L155)), #1's `finally` flips **Stop** back to **Again** and re-enables **Insert** while #2 is running (or overwrites the shown picture). Task 2's test only covers `Stop` + late answer without starting **Again**.
  3. **Stray key on open:** Unlike `ApprovalForm`'s `ReadOnly = true` `MemoEdit`, `ImageForm`'s box is editable. DevExpress `MemoEdit`/`TextEdit` selects all on focus before `Shown` runs `DeselectAll()`, so a stray key typed right as the dialog activates can replace the entire description (Review Focus #3).
- **Fix:** Capture `var prompt = box.Text.Trim();` before `await make(...)`; track `CancellationTokenSource? active` and guard every post-`await` path (including `finally`) with `if (IsDisposed || active != cts) return;` (disposing each `cts` in its own `using`); disable auto-select-all on focus (`SelectionLength = 0` on `Enter` in addition to `Shown`). Add tests for edit-during-`Make` and `Make -> Stop -> Again -> late #1`.
- **Status:** VERIFIED (missing guards/tests in plan); ASSUMPTION on exact timing of WinForms input queue vs `Shown` for stray keystrokes.

#### Finding 8 — SHOULD-FIX — `HttpClient` 600s timeout (`TaskCanceledException`) mistaken for user `Stop`
- **Where:** [2026-12-27-images.md](file:///C:/Projects/woord/docs/plans/2026-12-27-images.md#L25), [2026-12-27-images.md](file:///C:/Projects/woord/docs/plans/2026-12-27-images.md#L48), compare [AiClient.cs](file:///C:/Projects/woord/Woord/Ai/AiClient.cs#L36)
- **Concrete input:** The image provider hangs for 600 seconds and `HttpClient` times out with `TaskCanceledException` (`: OperationCanceledException`) while `cancellation.IsCancellationRequested` is `false`. Task 1 says "a cancellation stays an `OperationCanceledException`"; if caught unconditionally as cancellation, `ImageForm` silently behaves as if the user pressed **Stop** and shows no error.
- **Fix:** Only rethrow as `OperationCanceledException` when `cancellation.IsCancellationRequested` is `true` (matching [AiClient.cs](file:///C:/Projects/woord/Woord/Ai/AiClient.cs#L36)); convert a non-user-cancelled `OperationCanceledException` into `new HttpRequestException("The provider took too long to answer.")`.
- **Status:** VERIFIED.

#### Finding 9 — SHOULD-FIX — `gemini-3-pro-image` is not in `ImageModelGoogleGemini` in LLMTornado 3.8.87 docs and has no `Problem()` test
- **Where:** [2026-12-27-images.md](file:///C:/Projects/woord/docs/plans/2026-12-27-images.md#L40-L44), [LlmTornado.xml](file:///C:/Users/marti/.nuget/packages/llmtornado/3.8.87/lib/net10.0/LlmTornado.xml#L48291-L48353), [LlmTornado.xml](file:///C:/Users/marti/.nuget/packages/llmtornado/3.8.87/lib/net10.0/LlmTornado.xml#L14390)
- **Concrete input:** User chooses `Google` -> `gemini-3-pro-image` from Woord's own dropdown in `ImageSettingsForm`. In `LlmTornado.xml`, `ImageModelGoogleGemini` only defines `gemini-nano-banana-2.1`, `gemini-3.1-flash-image`, `gemini-3.1-flash-image-preview`, and `gemini-3.1-flash-lite-image`; `ModelGemini3ProImage` is only on `ChatModelGoogleGemini`. If `ImageModelGoogleGemini.IsNativeImageModel("gemini-3-pro-image")` returns `false`, `ImageMaker.Problem` will reject a model from Woord's own list with `"Woord cannot use this model yet. Choose one from the list."`.
- **Fix:** Add a Task 1 unit test asserting `ImageMaker.Problem` returns `null` for every `(provider, model)` in `ImageMaker.Models`, and drop `gemini-3-pro-image` from the list if `IsNativeImageModel` returns `false` for it in LLMTornado 3.8.87.
- **Status:** ASSUMPTION (verified absent from `ImageModelGoogleGemini` in `LlmTornado.xml`; runtime return value of `IsNativeImageModel("gemini-3-pro-image")` not executed).

---

### 6. Sharing `Insert` in `DocumentTools.Charts.cs` — chart behaviour that could change

#### Finding 10 — SHOULD-FIX — Shared `Place` and `OwnParagraph` can break chart error text, rollback on failure, or chart index
- **Where:** [DocumentTools.Charts.cs](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Charts.cs#L110-L147), [ChartToolsTests.cs](file:///C:/Projects/woord/Woord.Tests/ChartToolsTests.cs#L277-L284), [2026-12-27-images.md](file:///C:/Projects/woord/docs/plans/2026-12-27-images.md#L72)
- **Concrete input:**
  1. Cursor in a header/footer/textbox: [ChartToolsTests.cs](file:///C:/Projects/woord/Woord.Tests/ChartToolsTests.cs#L284) asserts the exact string `"Error: The cursor is in a header, footer or text box, where a chart cannot go. Use after or at_end."` (and line 277 asserts lowercase `"Error: the text to insert after is not in the document."`). Generalizing the message in shared `Place` breaks `ChartToolsTests.Goes_where_it_is_asked`.
  2. Chart creation in `other` fails or succeeds: [DocumentTools.Charts.cs](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Charts.cs#L121-L147) needs the *original* `paragraph` before `Change(...)` (to copy theme bytes into `other` and compute `TextWidth`), must run `OwnParagraph` *inside* `Change(document, () => ...)` so chart creation + formatting stays one undo step and a failing chart leaves the document untouched, and must compute `place = own.Range.Start.ToInt()` from the *returned* paragraph (when a new paragraph was inserted) so the returned chart number is right.
  3. Sizing must stay separate: charts only shrink when `shape.Size.Width > width` ([DocumentTools.Charts.cs](file:///C:/Projects/woord/Woord/Ai/DocumentTools.Charts.cs#L128)), never stretch to full text width or cap at half page height (note `DocumentTools.Charts.cs:17` already filters `ShapeType.Chart`, so inserted pictures do not disturb chart numbering).
- **Fix:** Parameterize `Place(string after, bool atEnd, string what, out string problem)` with `"a chart"` / `"a picture"` (preserving `FindParagraph`'s exact `problem` text); keep `OwnParagraph(Document, Paragraph)` returning the target `Paragraph` and call it only inside `Change(...)`; share only `TextWidth`, keeping chart shrink-only sizing separate (and guard `width > 0 && maxHeight > 0` for pictures on degenerate page margins).
- **Status:** VERIFIED.

---

### 7. Assumptions the plan depends on

1. **`ImageModelGoogleGemini.IsNativeImageModel("gemini-3-pro-image")` returns `true`** ([2026-12-27-images.md](file:///C:/Projects/woord/docs/plans/2026-12-27-images.md#L40-L44)) — **Test in plan:** none exists.
2. **LLMTornado 3.8.87 `ImageGenerations.CreateImage` honors `ImageGenerationRequest.CancellationToken` promptly** ([2026-12-27-images.md](file:///C:/Projects/woord/docs/plans/2026-12-27-images.md#L48)) — **Test in plan:** Task 1 (`Stop during the request` against `FakeModel`).
3. **LLMTornado never puts the API key before `" Request: {"` in error messages for Google, OpenAI, or xAI (e.g., no `?key=` in Google's error URL and always a leading space before `Request: {`)** ([2026-12-27-images.md](file:///C:/Projects/woord/docs/plans/2026-12-27-images.md#L23-L49)) — **Test in plan:** Task 1 (`HTTP 403 with JSON and 502 with HTML, without the key in the message`), if executed against all three providers including Google's `UrlResolver` and checking `ex.ToString()`.
4. **OpenAI's live API accepts `output_format: "jpeg"` on `gpt-image-2.6-flare` / `2.6-sunburst` / `2.5-*` (LLMTornado's XML doc says `gpt-image-1` only)** ([LlmTornado.xml](file:///C:/Users/marti/.nuget/packages/llmtornado/3.8.87/lib/net10.0/LlmTornado.xml#L47457)) — **Test in plan:** none automated (Task 1 tests serialized JSON against `FakeModel`; Task 4 defers live-key testing to Martin).
5. **`.NET 10 Control.InvokeAsync(Func<CancellationToken, ValueTask<T>>, CancellationToken)` does not cancel its returned `Task` eagerly while `ImageForm.ShowDialog(this)` is still running** ([DocumentTools.cs](file:///C:/Projects/woord/Woord/Ai/DocumentTools.cs#L253)) — **Test in plan:** none exists.
6. **Nothing mutates the document, changes `ReadOnly`/`Enabled`, or disposes `RichEditControl` while `ImageForm.ShowDialog(this)` is open** ([2026-12-27-images.md](file:///C:/Projects/woord/docs/plans/2026-12-27-images.md#L68-L70)) — **Test in plan:** none exists.
7. **A stray keystroke arriving as `ImageForm` opens cannot replace the editable description before `Shown` calls `DeselectAll()`** ([2026-12-27-images.md](file:///C:/Projects/woord/docs/plans/2026-12-27-images.md#L32-L58)) — **Test in plan:** none exists.
8. **`System.Drawing.Image.FromStream` accepts all PNG/JPEG payloads returned by Google, OpenAI, and xAI, and the preview control in `ImageForm` stays valid if the backing `MemoryStream` is closed** ([2026-12-27-images.md](file:///C:/Projects/woord/docs/plans/2026-12-27-images.md#L47)) — **Test in plan:** Task 1 tests synthetic valid/damaged bytes only; no test covers real provider outputs or repainting after stream disposal.
9. **Page text width and height (`Page.Height - Margins.Top - Margins.Bottom`) are always positive when sizing a picture** ([2026-12-27-images.md](file:///C:/Projects/woord/docs/plans/2026-12-27-images.md#L73)) — **Test in plan:** none exists.

BLOCKING: 3, SHOULD-FIX: 7, ACCEPTED-RISK: 0
