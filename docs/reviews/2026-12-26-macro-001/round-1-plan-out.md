**The plan is not ready to build.** Seven findings are blocking. Two of them let code from the model run, or get swapped, without the user's consent. The order in which `EditorLocks` restores the counters is correct.

I read the plan, D10, the code, the DevExpress source and your two spike projects. I built and ran nothing. Paths under `Win` are relative to `C:\Program Files\DevExpress 26.2\Components\Sources\Win\DevExpress.XtraRichEdit\DevExpress.RichEdit.Core`.

## Findings

### BLOCKING

**B1. `write_macro` can run the model's code while "only compiling".** (plan lines 39 and 76; design.md 95-97)
- `Compile` returns a `ScriptRunner<object>`, which comes from `Script.CreateDelegate()`. That emits the assembly, loads it into the process and binds a delegate.
- Input: a proposal containing `static class X { [System.Runtime.CompilerServices.ModuleInitializer] internal static void Go() { /* anything */ } }`. It has no `#r` or `#load`, so it passes the check. As far as I know, CoreCLR runs a module initializer when a delegate to a method in that module is bound, so before Run is pressed.
- `Script.Compile()` is no way out: from memory, it also builds the executor.
- Fix: split the two steps. `write_macro` uses only `script.GetCompilation().GetDiagnostics()`, with no emit and no load. `CreateDelegate` is called only after Run.
- ASSUMPTION on the runtime behaviour. VERIFIED that the plan puts the delegate in the shared `Compile`. Test: compile a macro with a module initializer that sets a static or environment value, and assert it is untouched.

**B2. The model can swap the code under the user's eyes.** (plan lines 67-69, 76)
- `Show(name, code)` has no rule for when the window already holds something.
- Input: in one answer the model calls `write_macro` twice, harmless code first and other code 20 seconds later. The user has read the first, presses F5 and runs the second. The same call also replaces the user's own unsaved code.
- It gets worse because the host sets its copy of the code at once, while the page shows it later.
- Fix: a proposal never replaces what is in the window by itself.
  - If the window has unsaved code or an unhandled proposal, `Show` returns false and the tool tells the model so.
  - Otherwise, show a "New proposal, show it" button that the user clicks.
  - The same rule applies when a ribbon run opens the window for output.
- VERIFIED: the plan has no such rule, and `ChatPanel` puts no limit on tool calls per answer (`ChatPanel.cs:124`).

**B3. A proposal with the name of an open macro overwrites that macro without a question.** (plan lines 30, 67, 69)
- Save asks only "when the file on disk is not what this window read or wrote", and Run saves first.
- Input: the user opens `Invoice` (read by this window) and asks the chat to improve it. The model proposes `Invoice`. The file on disk is still what the window read, so Run overwrites the user's macro silently. This contradicts review focus 4.
- Fix: a proposal clears the remembered file content, so the first save over an existing file always asks. Remember the content per name, so that typing another existing name also asks.
- VERIFIED against the plan text.

**B4. Editor commands silently do nothing during a run.** (plan lines 17, 47; `Form1.cs:150`)
- `RunBusy` sets `richEditControl.Enabled = false`. These pass it on:
  - `InnerRichEditControl.cs:192`: `Enabled => Owner.Enabled`
  - `InnerRichEditDocumentServer.cs:1643`: `IsEditable => !ReadOnly && Enabled`
  - `RichEditCommand.cs`: `ApplyCommandRestrictionOnEditableControl`
  - `DevExpress.Data\Controls\Common\Commands.cs:126-131`: `Execute` skips a disabled command without an error
- Input: `new ToggleFontBoldCommand(Editor).Execute()`, or `Editor.Undo()`, which is also a command (`InnerRichEditControl.cs:912`). Nothing happens and Woord reports "done".
- The spike measured commands with an enabled editor, so the planned test at line 47 will fail.
- Fix: block input without changing `Control.Enabled`, for example Win32 `EnableWindow(handle, false)` with the focus moved away. `DocumentTools.Change` then needs its own busy check, because it relies on `Enabled` (`DocumentTools.cs:231`). The alternative is to document `ForceExecute` for macros.
- VERIFIED.

**B5. A macro that replaces the content loses the unsaved document, and the recovery copy is deleted right after.** (plan lines 17, 22; design.md 90-92)
- Input: an unsaved letter and the very ordinary macro `Document.Text = Document.Text.Replace("a", "b");`. The same goes for `RtfText`, `HtmlText`, `Editor.LoadDocument(...)` and `CreateNewDocument()`.
- The setter goes through `BeginSetContent`/`EndSetContent` (`InternalAPI.cs:1121-1131`, `DocumentModel.cs:2447-2461` and `2630`), which create a new history. Undo is gone.
- `Modified` becomes false, because the new history starts unmodified (`DocumentHistory.cs:49-50, 77-79`). Closing then asks nothing.
- `DocumentClosing` is not raised for these calls (`InnerRichEditDocumentServer.cs:3353-3363`), so `ConfirmClose` never runs.
- So "one undo step per run" is not true for this group, and the plan mentions only load and New.
- Fix: `EditorLocks` already has the model, so compare the `History` object before and after the run. If it changed:
  - set `Modified = true` when the content was replaced in place;
  - keep the recovery copy and offer "open the previous text in a new window".
- VERIFIED in the source, not run.

**B6. `RecoveryCopy` cannot let go of a copy without deleting it.** (plan lines 54-56, 78-79)
- `Dispose` closes and deletes, and `Title` and `Time` are available only after `Claim`. Two planned paths need a release without deletion:
  - **Cancel, "asks again next time".**
  - **Yes in a window started with a file.** The first window holds the claim, so the second window's `Claim` returns null and shows nothing. When the first window closes, it disposes the claim and deletes the only copy.
- A second trap: if the copy's path is passed to `Program.OpenWindow`, `Form1` opens it through `OpenFile` (`Form1.cs:69-70`). `CurrentFileName` then points into the Recovery folder, and the user saves into a file that is later deleted.
- Fix: separate `Dispose` (release) from `Delete`. Release before starting the other window, and start it without a file argument so that it makes the offer itself. Delete only after No, or when the recovering window closes normally.
- VERIFIED against the plan's contract.

**B7. The busy check comes seconds before the lock.** (plan lines 74-75; `Form1.cs:147-150`)
- `RunMacro` checks `busy`, then awaits the compile (2.6 s the first time), and only `RunBusy` sets `busy`. In that gap everything is still enabled.
- Input 1: F5 twice, or held down. Both calls pass the check and the macro runs twice.
- Input 2: Run, then open another file. The macro runs on a document the user did not choose.
- Input 3: Run, then start a merge or PDF conversion. `RunBusy` has no guard of its own, so the second call overwrites `busy`, and whichever finishes first unlocks the editor while the other is still going.
- Fix: put the compile, the copy and the run inside one `RunBusy`, and make `RunBusy` refuse when `busy != null`. Ignore repeated keys for F5.
- VERIFIED.

### SHOULD-FIX

**S1. Closing the window during a macro that awaits.** (`Form1.cs:221-227`)
- `OnFormClosing` does not look at `busy` before asking. Input: `await Task.Delay(5000)` halfway through a macro, then the X.
- "Yes" saves the half-changed document over the original.
- After closing, the macro's continuation may never run, because the message loop has ended. The copy then stays behind and is offered next time, even after "No". If the continuation does run, `Restore` works on a disposed control.
- Fix: while a macro runs, cancel the close and signal `Cancellation`. If the user insists, restore the locks first, then ask. Delete the copy in `FormClosed`.
- VERIFIED for the closing path; ASSUMPTION for the continuation.

**S2. Code can be hidden from the reader.** (plan lines 63-68)
- Monaco's defaults in your bundle are `wordWrap: "off"` and `stopRenderingLineAfter: 10000`, and the spike's `editor.js` changes neither.
- Input: a proposal with `Print("hi");`, 300 spaces, then the real code. The user sees only the first part. Past column 10,000 it is not drawn at all.
- `ApprovalForm` already guards against this kind of trick for MCP calls.
- Fix: `wordWrap: 'on'`, and let `write_macro` refuse very long lines.
- VERIFIED.

**S3. A link in proposed code can open a web address without Run.** (plan line 65)
- Monaco makes URLs clickable by default. Ctrl+click asks for a new window, and `NavigationStarting` on the page does not cover that. The spike does not handle it either.
- Fix: `links: false`, and handle `NewWindowRequested` with `Handled = true`.
- ASSUMPTION that the default behaviour applies. Test: raise `window.open` from the page and assert that nothing opens.

**S4. Half-written and undeletable copies.** (plan lines 54-55)
- Killed while writing: half a docx is offered as a recovery and will not open.
- Not flushed before the run: a tail still in the `FileStream` buffer is lost when the process is killed.
- Delete fails because a virus scanner holds the file (`AppSettings.cs:64-70` already allows for that): a copy of a successful run is offered later.
- Fix: `Flush(true)` before the run. On `Delete`, first `SetLength(0)` through the open handle, and let `Abandoned()` skip and clean up empty files. If a copy cannot be opened, say so and do not delete it unasked.
- ASSUMPTION: the plan does not specify any of this.

**S5. The macro window's closing question must be able to stop the document window.** (plan line 69)
- When the owner closes, the macro window gets `FormClosing` with reason `FormOwnerClosing`.
- If "Yes, save" fails (bad name, overwrite refused, disk error), it must set `Cancel`, or the code is lost.
- If the window hides instead of closing, it must not do that for this reason, or Woord can never close.
- After "No" it must keep the code, because the document question that follows may still be cancelled.
- ASSUMPTION: WinForms behaviour from memory, and no test is planned.

### ACCEPTED-RISK

**A1. Work that outlives the run.** A macro that forgets an `await`, or subscribes to an event, goes on after the locks are restored and the copy is deleted. It can leave a Begin open again. Mention it in the README. VERIFIED: nothing in the plan covers it.

**A2. `Restore` can throw.** `BatchUpdateHelper.EndUpdate` calls `OnEndUpdate` before it lowers the counter (`DevExpress.Data\Controls\Common\BatchUpdateHelper.cs:97-99`). An exception there leaves the editor locked. In that case keep the recovery copy and tell the user to restart. ASSUMPTION: I have no macro that triggers it.

**A3. Two offers for one document.** A window that opened a recovered copy and is then killed during a new run leaves the old copy and the new one. The same happens with a stale copy after the recovered document was saved. Nothing is lost. Releasing and deleting the old copy after the first successful save solves most of it. VERIFIED against the plan.

## Answers

**1. Earlier rounds.** None, skipped.

**2. EditorLocks.**
- **Order:** correct. Every model `EndUpdate` also ends a history transaction (`DocumentModel.cs:2992-3007`), so the history has to come last. Lowering the model while the control is still locked is also right.
- **No endless loop:** `EmptyHistory` and `DisabledHistory` both raise the level through the base class, so the loops end, even when a macro switches off Undo.
- **Replaced document:** the counters come out right (spike cases 13 and 14), but the content and the modified flag do not (B5).
- **Awaiting:** the chat's read tools open and close in one go on the UI thread, so they do not disturb the levels.
- **Missed:** late work (A1) and an exception inside `Restore` (A2). A table's own `BeginUpdate` counter is also not restored; the model lock it takes is, so I see no harm.

**3. What can still happen during a run.**
- **Synchronous macro:** nothing, because no messages are handled.
- **Macro that awaits or shows a dialog:**
  - The document window can be closed (S1).
  - The chat panel stays enabled. Its edits are refused through `Enabled`, but it can still read, and it can call `write_macro` (B2).
  - The macro window stays enabled, and its Run is stopped by `busy`.
- **Second run:** the real gap is before the run (B7).
- **DevExpress AI commands:** these use a modal dialog for this editor (`UseDialog => true`), so they cannot overlap once it is open.

**4. Recovery.**
- **Only copy lost:** B5 and B6.
- **Offered wrongly:** S1, S4 and A3.
- **Several processes:** sound. A file held open cannot be claimed, and two claims exclude each other, provided `Claim` opens for writing.
- **Opened but not yet saved, then killed:** offered again, correct.
- **Saving the copy:** does not clear `Modified`; only the save commands do (`SaveDocumentCommand.cs:61`, `SaveDocumentAsCommand.cs:63`).

**5. write_macro.**
- **Other file or network access while compiling:** I know of none through the compiler itself. From memory, scripting passes no XML reference resolver and no strong-name provider, and assembly attributes are not allowed in scripts. The larger problem is running code (B1).
- **`OpensFiles`:** must parse with script options, or its tree can differ from the one that is compiled.
- **Swapping the code:** yes (B2). Hiding it is also possible (S2).

**6. Closing.** The order is safe: WinForms asks the owned macro window first, and `Form1` returns early when that cancels (`Form1.cs:223-224`). Neither is lost if S5 is followed. The chat is stopped only in the second question (`Form1.cs:215`), so stop it before the first one; otherwise a proposal can arrive behind the question.

**7. Assumptions.**

| Assumption | Test |
|---|---|
| Compiling never runs code | None; add one (B1) |
| Commands work with a disabled editor | Planned (line 47); will fail (B4) |
| Counters are restored after 15 ways to break off | Planned (lines 45-46); the spike covers it with an enabled editor |
| One undo step per run | Planned; add `Document.Text = ...` (B5) |
| Replacing the document with merge data chosen (`DocumentLoaded` calls `RefreshRecord` inside the update) | None |
| The internal `DocumentModel` stays reachable | Planned; the tests break on an upgrade |
| A killed process leaves a complete, claimable copy | Unit tests only close the copy; the kill is manual (Task 5) |
| A run started twice runs once | None; add one (B7) |
| A second proposal does not replace the first | None; add one (B2) |
| Saving over an open macro after a proposal asks | None; add one (B3) |
| The page sends every change before Run or Save | None; true in the spike's `editor.js`, which posts on each change |
| An owned window is asked first and can cancel | None |
| Nothing is loaded from the internet | None for new windows (S3); the WebView2 runtime's own traffic was not checked |
| Several Woord processes can share one WebView2 data folder | None |

BLOCKING: 7, SHOULD-FIX: 5, ACCEPTED-RISK: 3
