# Round 2, implementation: decisions

Reviewer: Gemini (agy), `gemini-4-neon-high`, conversation `7a2d4d4a-9b7f-4ab0-9f8d-e20e61db6813`. 762 s, one run. Input 781,656 tokens
(another 8,163,526 cached), output 86,011. Not priced by the tool.

Result: 4 / 1 / 0 (blocking / should-fix / accepted risk). Round 1: 9 fixed or obsolete, 2 not entirely (F1 and F11; they return below).

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| R2-1 The answer about saving still counts after a shutdown that did not happen | TAKEN-DIFFERENTLY | Every try to close says again whether there was an answer | `Autosave.MayGo`, both `OnFormClosing` |
| R2-2 A second macro can start while the question about a replaced document is open | REJECTED | `ShowDialog` disables all windows of the thread, not only the owner (WinForms, `DisableWindowsForModalLoop`), and `MacroForm.Listening` looks at that. An exception between `Pause` and the `try` would need a macro without a valid name | |
| R2-3 Going back after a macro ignores that loading failed, and asks for a password | TAKEN | The password is given by Woord; when it fails, the copy stays and the real file name does not come back | `Form1.RunMacro`, `LoadCopy` |
| R2-4 Something can happen before the recovered workbook is finished | TAKEN in part | The hand test found the real case: `DocumentLoaded` came after our `BeginInvoke`, and the copy was lost. Now it waits for that event. New, Open or closing in between is REJECTED: Windows hands out the posted messages before keys and clicks, and a window that closes in between leaves the copy | `SheetForm.OpenRecovered` |
| R2-5 A PDF that is being opened and the questions about copies come at the same time | TAKEN | The questions come first | `Form1`, `Shown` |

Assumptions that got a test: a window that Windows closes without an answer, also after a shutdown that was called off (with the real messages); going
back in a document with a password; starting a window for a recovered workbook. Tried by hand in the real windows: both kinds killed after
a minute, the questions, a workbook and a document opened from a copy, and the renewed copies a minute later. Without a test: VBA macros in a
workbook, the longer wait after a slow copy, and not copying while a mouse button is down.

## Fixed after the last review

Read by no reviewer: findings R2-1, R2-3, R2-4 and R2-5 above, about 40 lines, in the commit of APP-002.
