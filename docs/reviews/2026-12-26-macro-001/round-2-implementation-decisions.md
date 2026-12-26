# Macros, implementation review, round 2: decisions

- Reviewer: Gemini through agy, `gemini-4-neon-high`, conversation b66bc47b-769d-4681-818b-ad4285c5fa13. 527 s, 159,339 input +
  860,314 cached + 69,566 output tokens (57,465 of them thinking); not priced by the tool. The tree was the same afterwards.
- Counts: BLOCKING 4, SHOULD-FIX 3, ACCEPTED-RISK 1. Round 1, according to the reviewer: B1, B2, B3, B5, B6, S2 to S5 FIXED; B4, B7,
  S1 and A2 NOT FIXED in full, which are the findings B1, S3 and S2 below.
- "Driver" is a scratch program that works the real Woord window; it is not in the repo.

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| B1 Keys in the code window come past the filter | TAKEN-DIFFERENTLY | The browser is another process, so the filter never sees them. The macro window has a `Running` flag, and each key carries the time it was pressed: what was pressed before the end of a run does not count. Typing stays possible and harms nothing | `MacroForm.Running`, `CodeEditor.IgnoreEarlierKeys`; driver: F5, Ctrl+S, F5 while Woord is frozen, and the same key idle does run |
| B2 Run while the code is not on the screen | TAKEN | Reproduced: Run was available before the page was there. Run and Save are off until it is, and the buttons go past the page, so what was typed just before arrives first | `CodeEditor.Ready`, `PressRun`; `The_chat_does_not_change_an_open_macro_window`; driver |
| B3 Races between Woord processes over a copy | TAKEN | The file now stays open while it is renamed, which needs no mutex. The copy is held while Woord asks about it | `A_copy_in_the_making_is_never_taken_for_an_abandoned_one` (fails with the old order) |
| B4 A key that arrives after closing | TAKEN | Two checks on `IsDisposed`. Not reproduced | `CodeEditor.Receive` |
| S1 The browser process ends | TAKEN | The window says so, Run and Save go off, and closing still offers to save the code | driver: page crash and browser killed |
| S2 `DoEvents` with a broken editor, or one that throws | TAKEN | Skipped when broken, and the clean-up is in a `finally` | `Form1.RunMacro` |
| S3 Macro window closes during a run | TAKEN | Reproduced | `MacroForm.OnFormClosing`; the same test; driver |
| S3, second part: stop the chat before the question about the code | REJECTED | A proposal cannot change a visible window (`Propose`), so at worst a bar appears behind the question. The chat is stopped before the question about the document | `The_chat_does_not_change_an_open_macro_window` |
| A1 Dropping onto the editor, and a macro that disposes the editor | TAKEN | Cheap: dropping is off during a run, and a disposed editor counts as broken, so the copy stays. Not tried | `Form1.RunMacro`, `Macro.Run` |
| Remark in answer 2: the status bar promises Undo after a replaced document | TAKEN | | `Form1.RunMacro` |

Assumptions without a test in the repo, seen with the driver only: both answers to the question about a replaced document, `/recover`,
the order of the questions on closing, and that saving the copy leaves `Modified` alone. Not checked at all: whether the
compiler touches files or the network without `#r` and `#load`, and what the WebView2 runtime itself sends.

## Fixed after the last review

All fixes in the table are in the commit of MACRO-001 and were read by no reviewer. What Martin can see of them: Run and Save are grey for
about half a second when the macro window opens; the macro window does not close while a macro runs; a message in the place of the
code when the browser stops.
