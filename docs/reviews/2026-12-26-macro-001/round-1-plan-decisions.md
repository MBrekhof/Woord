# Macros, plan review, round 1: decisions

- Reviewer: in-session Anthropic subagent (session model; Vibe's allowance is used up until 2027-01-01).
  claude-opus-5-6, 354 s, 12 model calls, 212,915 input + 1,258,891 cached + 39,229 output tokens; not priced by the tool.
- Counts: BLOCKING 7, SHOULD-FIX 5, ACCEPTED-RISK 3. First round, nothing earlier to check.
- "Spike" below is a scratch project against DevExpress 26.2.3 and Roslyn 5.13.0.

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| B1 Compiling runs a module initializer | TAKEN | Spike: `Script.Compile()` runs it, `GetCompilation().GetDiagnostics()` does not | Task 1, `Check` |
| B2 The model can swap the code before F5 | TAKEN | The plan had no rule for it. An open window never changes by itself; a button shows the proposal | Task 3, `Propose` |
| B3 A proposal overwrites the macro that is open | TAKEN | Follows from the save rule as written. A proposal forgets what is on disk, and the memory is per name | Task 3 |
| B4 Commands do nothing in a disabled editor | TAKEN-DIFFERENTLY | Spike: bold stays off, without an error. The editor stays enabled; a message filter swallows the input, so no Win32 calls and no change in `DocumentTools`, because the chat is stopped before the run | Task 4 |
| B5 Replacing the text loses undo and the modified flag | TAKEN | Spike: `Text =`, `HtmlText =`, load and New do, and so does `RtfText =` when the text differs. The history object tells; Woord then asks to keep the text or go back | Task 1 `Replaced`, Task 4 |
| B6 A copy cannot be let go without deleting it | TAKEN-DIFFERENTLY | `Dispose` lets go, `Delete` deletes. The other window gets `/recover <copy>` instead of asking a second time | Tasks 2 and 4 |
| B7 The busy check comes before the compile | TAKEN | `busy` is set before the first await, and `RunBusy` refuses a second action | Task 4 |
| S1 Closing during a macro that awaits | TAKEN | Closing is refused while a macro runs. `Cancellation` is dropped: nobody could press Cancel | Task 4 |
| S2 Code hidden to the right | TAKEN | Lines wrap; a proposal with a line over 1000 characters is refused | Tasks 1 and 3 |
| S3 Links in the code | TAKEN | Links off, new windows and navigation elsewhere refused | Task 3 |
| S4 Half-written and undeletable copies | TAKEN | Written beside, flushed, renamed; emptied before it is deleted | Task 2 |
| S5 The macro window must be able to stop closing | TAKEN | A failed save cancels, also when the owner closes | Task 3 |
| A1 Work that outlives the run | ACCEPTED-RISK | Cannot be prevented without a sandbox; goes into the README | Task 5 |
| A2 Restoring the locks can throw | TAKEN | Cheap: the copy stays and the user is told | Task 1 `Broken` |
| A3 Two offers for one document | ACCEPTED-RISK | Nothing is lost, and it takes two killed runs | |

Assumptions without a test in the first plan now have one in tasks 1 to 4, except: WinForms asks an owned window first (seen by hand
in task 5), several processes share one WebView2 folder (by hand), and the WebView2 runtime's own traffic (not checked).
