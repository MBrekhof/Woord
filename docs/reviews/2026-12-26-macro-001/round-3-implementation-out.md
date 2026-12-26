## Findings

### BLOCKING

**B1. `CodeEditor` sets `Ready = true` and sends `{ code }` on `{ ready: true }` before Monaco has received the initial code — typing in a new macro can be wiped out, and F5 in Monaco can run code before it is on screen.**
- **Where:** [CodeEditor.cs](file:///C:/Projects/woord/Woord/Macros/CodeEditor.cs#L130-L147), [editor.js](file:///C:/Projects/woord/Woord/Macros/Monaco/editor.js#L13-L16), [editor.js](file:///C:/Projects/woord/Woord/Macros/Monaco/editor.js#L25-L32), [editor.js](file:///C:/Projects/woord/Woord/Macros/Monaco/editor.js#L49)
- **Concrete input:**
  1. *Macro data loss:* Click Ribbon **New** (`code == ""`), then start a Ribbon macro that runs synchronously for ~2–3 s (or hit any UI stall while WebView2 finishes loading). Out-of-process WebView2 loads Monaco, posts `{ ready: true }`, and displays an empty editable editor; the user types their new macro (which posts `{ code: "..." }` behind `{ ready: true }`). When Woord's UI thread pumps messages, `Receive` handles `{ ready: true }` first while `code` is still `""`, sending `{ dark, code: "", problems }` back to JS, then handles `{ code: "..." }`. When JS receives `{ code: "" }`, `model.setValue("")` erases everything the user typed and `onDidChangeContent` posts `{ code: "" }` back to C#, erasing C#'s copy too.
  2. *Running code not yet on screen:* Open or propose a macro with non-empty code; press **F5** inside Monaco between `host.postMessage({ ready: true })` ([editor.js:49](file:///C:/Projects/woord/Woord/Macros/Monaco/editor.js#L49)) and JS receiving `{ dark, code, problems }`. C# processes `{ ready: true }` (`Ready = true`), then `{ key: "run" }`, executing `editor.Code` while Monaco on screen was still empty.
- **Fix:** Use a two-step handshake: create Monaco with `readOnly: true`, ignore F5/Ctrl+S until initialized, and post `{ loaded: true }`. On `{ loaded }`, C# sends `{ init: true, dark, code, problems }` without setting `Ready = true` yet. On `{ init }`, JS suppresses the echo from `model.setValue(data.code)`, sets `readOnly: false`, and posts `{ ready: true }`; only then does C# set `Ready = true`.
- **Status:** **VERIFIED** for the C#/JS message ordering; **ASSUMPTION** on exact WebView2 IPC queueing while the UI thread is blocked.

**B2. Queued `Run`/`Save` callbacks can execute during `MacroForm.LeaveCode()`'s modal prompt on close — saving/running even if the user clicks No/Cancel, and closing `MacroForm` mid-run; disposal also has a `BeginInvoke` race.**
- **Where:** [CodeEditor.cs](file:///C:/Projects/woord/Woord/Macros/CodeEditor.cs#L130-L147), [MacroForm.cs](file:///C:/Projects/woord/Woord/Macros/MacroForm.cs#L66-L67), [MacroForm.cs](file:///C:/Projects/woord/Woord/Macros/MacroForm.cs#L156-L163), [MacroForm.cs](file:///C:/Projects/woord/Woord/Macros/MacroForm.cs#L204-L208)
- **Concrete input:**
  1. With unsaved code in `MacroForm`, press F5 / Ctrl+S in Monaco or click **Run** / **Save** (now an async round-trip through WebView2 + `BeginInvoke`), then immediately click **X** or press **Alt+F4** before the `BeginInvoke` runs. `OnFormClosing` evaluates `running` (`false`) before calling `LeaveCode()` in `e.Cancel = running || !LeaveCode();` ([MacroForm.cs:207](file:///C:/Projects/woord/Woord/Macros/MacroForm.cs#L207)) and opens `"Do you want to save...?"`. Because `CodeEditor.IsDisposed` is still `false` during the modal dialog, its message loop runs the queued `BeginInvoke`:
     - **Ctrl+S / Save** runs `Save()`, overwriting the file on disk (or stacking a second modal dialog) before the user clicks No/Cancel.
     - **F5 / Run** runs `Save()` and starts `runMacro` (`running = true`); when the user then clicks No or Yes on `"Do you want to save?"`, `LeaveCode()` returns `true` and `e.Cancel` becomes `false || !true == false`, closing and disposing `MacroForm` while the macro is still running.
  2. Double-clicking **Run** or **Save** when `Save()` opens a modal prompt (`"Replace it?"` / `"Give the macro a name."`) lets the second in-flight round-trip re-enter `Run()`/`Save()` inside the modal loop.
  3. If `WebMessageReceived` arrives while `CodeEditor` is mid-disposal (`Disposing == true` or `!IsHandleCreated`, before `IsDisposed` becomes `true`), [CodeEditor.cs:132](file:///C:/Projects/woord/Woord/Macros/CodeEditor.cs#L132) passes and `BeginInvoke` ([CodeEditor.cs:147](file:///C:/Projects/woord/Woord/Macros/CodeEditor.cs#L147)) throws `InvalidOperationException`.
- **Fix:** Guard `Receive` with `if (IsDisposed || Disposing || !IsHandleCreated) return;` and check `!IsDisposed && !Disposing` inside `BeginInvoke`. In `MacroForm`, guard `Run()` and `Save()` against re-entry while closing or inside a dialog (`bool busyDialog`), and re-check `running` after `LeaveCode()` (`e.Cancel = running || !LeaveCode() || running;`).
- **Status:** **VERIFIED**.

---

### SHOULD-FIX

**S1. `Form1.RunMacro` sets `macroRunning`/`macroWindow.Running` and installs `InputBlock` before `try`; running again after `Editor.Dispose()` throws on `richEditControl.Options.Behavior` and permanently locks both windows.**
- **Where:** [Form1.Macros.cs](file:///C:/Projects/woord/Woord/Form1.Macros.cs#L84-L101)
- **Concrete input:** Macro 1 runs `Editor.Dispose();` — the A1 fix returns `Broken: true`, keeps the recovery copy, warns the user to close without saving, and leaves `Form1` and `MacroForm` open. If the user presses Run again before closing, lines 85–89 set `macroRunning = true`, `macroWindow.Running = true`, and call `Application.AddMessageFilter(block)`, and line 90 reads `richEditControl.Options.Behavior` on the disposed `RichEditControl` (`InnerControl == null`), throwing `NullReferenceException` *before* `try` at line 101. `finally` never runs: `InputBlock` stays installed, `busy` stays non-null, and `macroRunning` / `macroWindow.Running` stay `true` forever, so neither `Form1` nor `MacroForm` can be closed.
- **Fix:** Return early with a warning if `richEditControl.IsDisposed` before setting state, and start `try` immediately after claiming `busy`/`macroRunning`/`macroWindow.Running` (making `drop` nullable so `finally` only restores it when saved).
- **Status:** **VERIFIED** for `Form1.Macros.cs:84-101` control flow and `RichEditControl.DisposeCommon()` clearing `innerControl` ([RichEditControl.cs:1555](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.XtraRichEdit/RichEditControl.cs#L1555)); **ASSUMPTION** that `RichEditControl.Options` returns `null` when `innerControl == null` (strongly indicated by `Options != null` at [RichEditControl.cs:95](file:///C:/Program%20Files/DevExpress%2026.2/Components/Sources/Win/DevExpress.XtraRichEdit/DevExpress.XtraRichEdit/RichEditControl.cs#L95)).

**S2. `CodeEditor.IgnoreEarlierKeys()` compares cross-process wall-clock times (`Date.now() > DateTimeOffset.UtcNow`), so a backward clock step (or same-ms tie) silently breaks Run and Save (including toolbar buttons) or lets a mid-run F5 fire after a run.**
- **Where:** [CodeEditor.cs](file:///C:/Projects/woord/Woord/Macros/CodeEditor.cs#L49), [CodeEditor.cs](file:///C:/Projects/woord/Woord/Macros/CodeEditor.cs#L146-L147), [editor.js](file:///C:/Projects/woord/Woord/Macros/Monaco/editor.js#L22), [editor.js](file:///C:/Projects/woord/Woord/Macros/Monaco/editor.js#L27)
- **Concrete input:**
  1. After a macro finishes (`IgnoreEarlierKeys()` stores `ignoreUntil = T`), Windows NTP or the user steps the system clock back by `N` seconds (or a press happens in the same millisecond as `IgnoreEarlierKeys()`). Because both shortcuts and `PressRun()`/`PressSave()` stamp `at: Date.now()`, every Run/Save click and F5/Ctrl+S has `at <= ignoreUntil` and is silently dropped until wall-clock time passes `T`.
  2. If the clock steps backward *during* a run, an F5 pressed before the step has `at > ignoreUntil` and triggers a second run after `finally`.
- **Fix:** Replace wall-clock timestamps with a FIFO drain barrier: on `IgnoreEarlierKeys()`, increment `ignoreSeq`, send `{ drain: ignoreSeq }` to `editor.js`, and drop incoming `{ key }` messages until `editor.js` echoes `{ drained: ignoreSeq }`. Any WinForms `PressRun()`/`PressSave()` sent afterwards is queued behind `{ drain }` in WebView2 and is never dropped; clock changes cannot break it.
- **Status:** **VERIFIED**.

**S3. `RecoveryCopy.Create` leaves the `.part` file behind on failure, and open-handle `File.Move` can fail when `%APPDATA%` is on a redirected profile / network share / non-NTFS volume.**
- **Where:** [RecoveryCopy.cs](file:///C:/Projects/woord/Woord/Macros/RecoveryCopy.cs#L19), [RecoveryCopy.cs](file:///C:/Projects/woord/Woord/Macros/RecoveryCopy.cs#L32-L44)
- **Concrete input:**
  1. `part.Write(docx)`, `part.Flush`, or `File.Move(path + Unfinished, path + Extension)` throws (e.g., disk full, AV lock, or unsupported open-handle rename). The `catch` block ([RecoveryCopy.cs:40-44](file:///C:/Projects/woord/Woord/Macros/RecoveryCopy.cs#L40-L44)) only calls `part.Dispose()`, leaving the full or partial `.part` file in `%APPDATA%\Woord\Recovery` until another Woord window starts.
  2. Because `RecoveryCopy.Folder` uses `%APPDATA%` (roaming profile, often redirected to an SMB share with Offline Files/CSC) rather than `%LOCALAPPDATA%`, renaming a file while `part` is open with `FileShare.Delete` can fail with `IOException` (`ERROR_SHARING_VIOLATION`) on Offline Files/CSC, Samba/older NAS shares, FAT32/exFAT, or VM shared folders — preventing every macro from running and piling up a full-size `.part` file per attempt.
- **Fix:** In `Create`'s `catch`, truncate and delete `path + Unfinished` (ignoring `IOException`/`UnauthorizedAccessException`, matching `Delete()`) before/after `part.Dispose()`. Move `RecoveryCopy.Folder` to `%LOCALAPPDATA%\Woord\Recovery` (machine-local crash state, like WebView2), or coordinate close + move + claim with a named mutex (`Local\Woord.Recovery`).
- **Status:** **VERIFIED** for `.part` left behind on failure; **ASSUMPTION** for SMB/CSC/non-NTFS rejecting open-handle rename.

---

### ACCEPTED-RISK

**A1. `CodeEditor` does not handle `RenderProcessUnresponsive` or failed page navigation, leaving Run and Save silently dead without telling the user.**
- **Where:** [CodeEditor.cs](file:///C:/Projects/woord/Woord/Macros/CodeEditor.cs#L108-L127), [CodeEditor.cs](file:///C:/Projects/woord/Woord/Macros/CodeEditor.cs#L152-L155)
- **Concrete input:** If the WebView2 renderer hangs (`CoreWebView2ProcessFailedKind.RenderProcessUnresponsive`), `ProcessFailed` ignores it, `Ready` stays `true`, Run/Save stay enabled, and clicking them sends `{ press }` into a hung renderer with no feedback. If `Macros/Monaco` fails to load (`NavigationCompleted` with `!IsSuccess`) or `editor.js` fails to initialize, `{ ready: true }` never arrives and Run/Save stay disabled forever with no message.
- **Fix:** Handle `RenderProcessUnresponsive` (e.g. `Ready = false` + `Tell(...)` or reload) and `NavigationCompleted` when `!e.IsSuccess` (`Tell(...)`), and wrap `core.Reload()` in `try/catch` falling back to `Tell(...)`.
- **Status:** **VERIFIED** for the missing handlers in `CodeEditor.cs`; **ASSUMPTION** on how WebView2 delivers `RenderProcessUnresponsive` in this setup.

---

## Answers

### 1. Round 2 findings status & test check

| Round 2 | Status | Evidence & Test Assessment |
|---|---|---|
| **B1** Keys in code window bypass `InputBlock` | **FIXED** *(new edge cases: **S1**, **S2**, **B2**)* | [MacroForm.cs:67,74-82,158](file:///C:/Projects/woord/Woord/Macros/MacroForm.cs#L74-L82), [Form1.Macros.cs:86,126](file:///C:/Projects/woord/Woord/Form1.Macros.cs#L86), [CodeEditor.cs:49,146-147](file:///C:/Projects/woord/Woord/Macros/CodeEditor.cs#L146-L147), [editor.js:22,27](file:///C:/Projects/woord/Woord/Macros/Monaco/editor.js#L22). Typing during a run is accepted. **No automated test** exercises `IgnoreEarlierKeys()`, `at > ignoreUntil`, or `Running` guarding `Run`/`Save` (`The_chat_does_not_change_an_open_macro_window` only checks `Running` on `Close()`). |
| **B2** Run/Save code not on screen or stale IPC | **NOT FIXED (incomplete)** *(see **B1**)* | [CodeEditor.cs:33-46,133-136](file:///C:/Projects/woord/Woord/Macros/CodeEditor.cs#L33-L46), [MacroForm.cs:61-64,212-213](file:///C:/Projects/woord/Woord/Macros/MacroForm.cs#L61-L64), [editor.js:27](file:///C:/Projects/woord/Woord/Macros/Monaco/editor.js#L27). Missing runtime / pre-`ready` buttons and button-vs-typing IPC are addressed, but `Ready = true` is set before `{ code }` reaches Monaco (**B1**). Test `The_chat_does_not_change_an_open_macro_window` ([MacroTests.cs:317](file:///C:/Projects/woord/Woord.Tests/MacroTests.cs#L317)) is **real only for initial disabled button state** — it runs no message loop, so WebView2 never loads and `Ready == true` / `PressRun` / `PressSave` are not exercised. |
| **B3** `RecoveryCopy` cross-process races | **FIXED** *(on local NTFS; see **S3**)* | [RecoveryCopy.cs:14-44,64,82](file:///C:/Projects/woord/Woord/Macros/RecoveryCopy.cs#L14-L44), [Form1.Macros.cs:181-193](file:///C:/Projects/woord/Woord/Form1.Macros.cs#L181-L193), [Form1.cs:72](file:///C:/Projects/woord/Woord/Form1.cs#L72). Test `A_copy_in_the_making_is_never_taken_for_an_abandoned_one` ([MacroTests.cs:276-299](file:///C:/Projects/woord/Woord.Tests/MacroTests.cs#L276-L299)) is **real** and genuinely exercises concurrent `Create` vs `Abandoned()` on local NTFS (3 reader threads, 100 iterations). **No test** covers `OfferRecovery`, `OpenRecovered`, `Create` failure cleanup, or SMB/redirected folders. |
| **B4** Post-close `CodeEditor.Receive` / `BeginInvoke` | **NOT FIXED (incomplete)** *(see **B2**)* | [CodeEditor.cs:132,147](file:///C:/Projects/woord/Woord/Macros/CodeEditor.cs#L132-L147). Blocks after `IsDisposed == true`, but misses `Disposing || !IsHandleCreated` and misses queued `BeginInvoke` firing during `LeaveCode()`'s modal prompt while `IsDisposed == false`. **No automated test.** |
| **S1** `BrowserProcessExited` & reload `Ready` | **FIXED** *(except `RenderProcessUnresponsive`: **A1**)* | [CodeEditor.cs:90-98,108-126](file:///C:/Projects/woord/Woord/Macros/CodeEditor.cs#L90-L126). `Tell` clears `Ready` and hides `browser`; `NavigationStarting` clears `Ready` when `!e.Cancel`. **No automated test.** |
| **S2** `DoEvents()` when broken / throwing | **FIXED** | [Form1.Macros.cs:120-128](file:///C:/Projects/woord/Woord/Form1.Macros.cs#L120-L128). Skips `DoEvents()` when `IsDisposed || result?.Broken == true` and puts cleanup in an inner `finally`. **No automated test.** |
| **S3** (part 1) `MacroForm` closes during run | **FIXED** *(except `LeaveCode()` re-entry: **B2**)* | [MacroForm.cs:207](file:///C:/Projects/woord/Woord/Macros/MacroForm.cs#L207), [Form1.Macros.cs:86,126](file:///C:/Projects/woord/Woord/Form1.Macros.cs#L86). Test `The_chat_does_not_change_an_open_macro_window` ([MacroTests.cs:318-320](file:///C:/Projects/woord/Woord.Tests/MacroTests.cs#L318-L320)) is **real** for `OnFormClosing` cancelling when `Running == true` (and skipping `LeaveCode()`), though it does not test `Form1.RunMacro` toggling `Running`. |
| **S3** (part 2) Stop chat before code save prompt | **OBSOLETE** | Explicitly rejected in round-2 decisions and accepted in prompt (`Propose` does not alter a visible `MacroForm`, tested by [MacroTests.cs:302-329](file:///C:/Projects/woord/Woord.Tests/MacroTests.cs#L302-L329)). |
| **A1** OLE drop & `Editor.Dispose()` | **FIXED** *(introduces **S1** on retry)* | [Form1.Macros.cs:90-92,124](file:///C:/Projects/woord/Woord/Form1.Macros.cs#L90-L92) disables `behavior.Drop`; [Macro.cs:104](file:///C:/Projects/woord/Woord/Macros/Macro.cs#L104) returns `Broken: true` when `editor.IsDisposed`. **No automated test.** |
| **Remark in answer 2** Status bar promises Undo after replace | **FIXED** | [Form1.Macros.cs:160](file:///C:/Projects/woord/Woord/Form1.Macros.cs#L160) omits `" Undo takes it back."` whenever `result?.Replaced == true`. **No automated test.** |

### 2. `MacroForm.Running` and `IgnoreEarlierKeys`

- **Path where `Running` stays `true`:** Yes — **S1** ([Form1.Macros.cs:85-101](file:///C:/Projects/woord/Woord/Form1.Macros.cs#L85-L101)). If anything between `macroWindow.Running = true` (line 86) and `try` (line 101) throws — specifically `richEditControl.Options.Behavior` (line 90) when a user tries to run a macro again after a previous macro ran `Editor.Dispose()` — `finally` never executes and `Running` stays `true` forever. (If `macroWindow` was already disposed before a ribbon run, setting `Running = true`/`false` only touches fields and does not throw.)
- **Path where a key or button pressed *after* a run is ignored:** Yes — **S2** ([CodeEditor.cs:49,146-147](file:///C:/Projects/woord/Woord/Macros/CodeEditor.cs#L49), [editor.js:22,27](file:///C:/Projects/woord/Woord/Macros/Monaco/editor.js#L22)). If the system clock steps backward after `IgnoreEarlierKeys()` (NTP sync or manual adjustment), or if a press occurs in the same millisecond (`at == ignoreUntil`), `at > ignoreUntil` silently drops subsequent F5, Ctrl+S, **Run**, and **Save** presses until the clock catches up (or another run finishes / `MacroForm` is reopened).

### 3. Paths where Run or Save does nothing without telling the user

1. **`!editor.Ready` with F5 / Ctrl+S in a WinForms control (`name`, `output`, buttons):** `ProcessCmdKey` ([MacroForm.cs:210-216](file:///C:/Projects/woord/Woord/Macros/MacroForm.cs#L210-L216)) calls `editor.PressRun()`/`PressSave()`, `Send` sees `!ready` and drops it silently, and `ProcessCmdKey` consumes the key. (Expected while loading or after `Tell(...)` disables the buttons, though after `Tell` there is no Save shortcut — only closing prompts `LeaveCode()`.)
2. **Renderer hung (`RenderProcessUnresponsive`) or page failed to load (`NavigationCompleted` with `!IsSuccess` / broken Monaco asset):** `Ready` stays `true` on a hung renderer (Run/Save silently vanish in IPC) or stays `false` forever on load failure with no message (**A1**).
3. **Renderer crash (`RenderProcessExited`) mid-round-trip:** `{ press }` sent right before the crash is lost; `ProcessFailed` silently reloads the page without re-triggering or notifying.
4. **Backward wall-clock jump or same-ms tie (`at <= ignoreUntil`):** both keyboard shortcuts and Run/Save toolbar buttons are silently dropped (**S2**).
5. **Key pressed during a run (`running == true`)**: silently ignored (intended).

### 4. `CodeEditor.Ready` ordering & text loss / stale overwrite

- **Navigation / ready / page crash / browser crash / disposal:**
  - *Initial load & `RenderProcessExited` reload:* `NavigationStarting` clears `Ready = false` when `!e.Cancel`, `RenderProcessExited` clears `Ready = false` and calls `core.Reload()`, and `{ ready: true }` sets `Ready = true`. **Bug:** `Ready = true` is set *before* Monaco receives/applies `{ dark, code, problems }` (**B1**). Also, `RenderProcessUnresponsive` and failed `NavigationCompleted` are unhandled (**A1**), and `core.Reload()` is not guarded against throwing if the browser also died.
  - *Browser crash (`BrowserProcessExited`):* `Tell(...)` sets `Ready = browser.Visible = false` and shows the label, preventing later `Send` calls from hitting the dead `CoreWebView2` (except in the tiny window before `ProcessFailed` is dispatched). Closing `MacroForm` still saves `editor.Code` via `LeaveCode()`.
  - *Disposal:* `OnLoad` checks `!IsDisposed` after `EnsureCoreWebView2Async` and in `catch`; `ProcessFailed` and `Send` check `IsDisposed`; `Receive` checks `IsDisposed` but misses `Disposing || !IsHandleCreated` before `BeginInvoke` (**B2**).
- **Can text in the page be lost or replaced by older text?**
  - **Yes — B1:** On a `New` macro (`code == ""`), if the user types after `{ ready: true }` is posted by JS and before C#'s `{ dark, code: "", problems }` arrives (readily triggered if a Ribbon macro blocks the UI thread while WebView2 finishes loading), `model.setValue("")` replaces the user's text with the older `""` and echoes `{ code: "" }` back to C#, losing the macro.
  - On `RenderProcessExited`, any keystroke not yet delivered over IPC before the crash is replaced by C#'s last received `code` (inherent to renderer crash).

### 5. `RecoveryCopy` open-handle rename & failure residue

- **Local NTFS:** Sound. `FileStream(..., FileAccess.ReadWrite, FileShare.Delete)` shares `DELETE` access (which `MoveFileExW` / `NtSetInformationFile(FileRenameInformation)` opens with, alongside full share flags) while blocking `FileAccess.ReadWrite` from `RecoveryCopy.Claim` in any other process at every instant. Storing `FileName` separately from `file.Name` fixes the stale stream path after rename.
- **Network share / redirected profile (`%APPDATA%`):** Not reliably sound (**S3**). `RecoveryCopy.Folder` is under `%APPDATA%` (roaming). While Windows Server NTFS over SMB2/3 generally allows `FILE_SHARE_DELETE` open-handle rename, Offline Files (CSC) on redirected profiles, many Samba/NAS implementations, FAT32/exFAT, VM shared folders, and some minifilters reject renaming an open file with `ERROR_SHARING_VIOLATION`, making every macro fail to start.
- **What is left behind when rename fails:** `catch { part.Dispose(); throw; }` ([RecoveryCopy.cs:40-44](file:///C:/Projects/woord/Woord/Macros/RecoveryCopy.cs#L40-L44)) leaves the full-size `{title}~{guid}.part` file on disk in `Recovery` until another Woord window runs `Abandoned()` (**S3**). No `.docx` is left behind.

### 6. `OfferRecovery` and `OpenRecovered` copy lifecycle

- **`OfferRecovery`** ([Form1.Macros.cs:175-194](file:///C:/Projects/woord/Woord/Form1.Macros.cs#L175-L194)):
  - *No copies / all claimed:* `Select` is lazy, so `FirstOrDefault(c => c != null)` claims at most one copy; returns cleanly.
  - *`Yes` (`here == true`):* transfers ownership of `copy` to `OpenRecovered(copy)`.
  - *`Yes` (`here == false`):* calls `copy.Dispose()` (let go, kept on disk) *before* `Program.OpenWindow(...)`, so even if `OpenWindow` throws, `copy` is released and kept for next start.
  - *`No`:* `copy.Delete()` truncates, deletes, and always disposes (swallowing IO/auth errors).
  - *`Cancel` / dialog closed (`default`):* `copy.Dispose()` (let go, kept on disk).
  - *Exception between `Claim` and `switch`* (e.g., if `XtraMessageBox.Show` throws): `copy` is **not** wrapped in `try/catch`, so the handle remains open until GC finalization or process exit (rare, not a separate finding, but an unhandled exception gap).
- **`OpenRecovered`** ([Form1.Macros.cs:196-218](file:///C:/Projects/woord/Woord/Form1.Macros.cs#L196-L218)):
  - *`copy == null`:* tells the user and returns; nothing held.
  - *Success:* stores `recovered = copy` (kept open until `FormClosed` calls `recovered?.Delete()`, or kept on disk if killed). *(Pre-existing note outside round-3 diff: `LoadDocument`'s `bool` return is not checked if DevExpress returns `false` without throwing on corrupt input.)*
  - *Exception in `try`:* `catch (Exception e)` calls `copy.Dispose()` (let go, kept on disk) and informs the user.

### 7. Assumptions the round-3 fixes depend on

| Assumption | Test |
|---|---|
| `File.Move` on an open `FileStream` with `FileShare.Delete` succeeds atomically while blocking concurrent `Claim` calls | `MacroFolderTests.A_copy_in_the_making_is_never_taken_for_an_abandoned_one` ([MacroTests.cs:276-299](file:///C:/Projects/woord/Woord.Tests/MacroTests.cs#L276-L299)) *(local NTFS only; none for SMB/redirected `%APPDATA%`)* |
| `MacroForm.OnFormClosing` cancels closing and skips `LeaveCode()` when `Running == true` | `MacroFolderTests.The_chat_does_not_change_an_open_macro_window` ([MacroTests.cs:318-320](file:///C:/Projects/woord/Woord.Tests/MacroTests.cs#L318-L320)) |
| `MacroForm` `Run` and `Save` buttons start disabled before WebView2 is ready | `MacroFolderTests.The_chat_does_not_change_an_open_macro_window` ([MacroTests.cs:317](file:///C:/Projects/woord/Woord.Tests/MacroTests.cs#L317)) |
| `Form1.RunMacro` always toggles `macroWindow.Running` back to `false` and clears `InputBlock`/`busy`/`macroRunning` | None exists *(false on retry after `Editor.Dispose()`: **S1**)* |
| `Date.now()` in WebView2 and `DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()` in .NET stay monotonic and aligned (`at > ignoreUntil`) | None exists *(false on backward clock step / same-ms tie: **S2**)* |
| Routing `PressRun`/`PressSave` through WebView2 delivers all pending `{ code }` edits to C# before `{ key }` arrives, and enables `Run`/`Save` only after code is visible | None exists *(false for initial `{ ready: true }` window: **B1**)* |
| `CodeEditor.Receive` / `BeginInvoke` cannot fire `Run`/`Save` while `MacroForm` is closing or disposing | None exists *(false during `LeaveCode()` and mid-disposal: **B2**)* |
| `ProcessFailed` covers all WebView2 crash/hang modes and `Tell` disables Run/Save while preserving unsaved code on close | None exists *(incomplete for `RenderProcessUnresponsive` / failed navigation: **A1**)* |
| `Application.DoEvents()` is skipped when `result.Broken == true` and cleanup runs even if `DoEvents()` throws | None exists |
| `richEditControl.Options.Behavior.Drop = DocumentCapability.Disabled` blocks OLE drag-and-drop onto `RichEditControl`, and `Editor.Dispose()` preserves the recovery copy | None exists |
| `OfferRecovery` holds the claimed copy across `XtraMessageBox.Show` and hands off/deletes/releases it cleanly across windows | None exists |
| Status bar omits `" Undo takes it back."` after a replaced document | None exists |

BLOCKING: 2, SHOULD-FIX: 3, ACCEPTED-RISK: 1
