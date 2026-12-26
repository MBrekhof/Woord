# Macros, review of the fixes, round 3: decisions

- Asked for by Martin. Reviewer: Gemini through agy, `gemini-4-neon-high`, conversation c24b81a8-bbbf-4b76-9adf-ce6ad816276a. 477 s,
  108,894 input + 812,754 cached + 62,412 output tokens (53,458 of them thinking); not priced by the tool. A first run (conversation
  583cebcf-8ba0-4a3d-83e5-8c04755aa2de) was stopped halfway by Claude by mistake and gave nothing; its tokens are unknown.
- Counts: BLOCKING 2, SHOULD-FIX 3, ACCEPTED-RISK 1. Round 2, according to the reviewer: B1, B3, S1, S2, S3, A1 and the remark FIXED; B2 and B4
  NOT FIXED in full, which are B1 and B2 below.
- `round-3-fixes.diff` was made afterwards by undoing the fixes. It holds every fix, but its old side could not be proven equal
  to what round 2 saw (another hash).
- "Driver" is a scratch program that works the real Woord window; it is not in the repo.

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| B1 Typing before the code has arrived is lost, F5 at that moment runs | TAKEN | Reproduced, both. The page is read-only until it has the code of Woord, and only then reports itself ready | `loaded` and `ready` in `CodeEditor.Receive`, `start` in `editor.js`; driver |
| B2 Run and Save act behind an open question | TAKEN-DIFFERENTLY | Reproduced. One check instead of flags: a question disables the window, and then keys and buttons that arrive do not count. That holds for questions of the document window too | `MacroForm.Listening`; driver |
| B2, third part: a message during disposal | TAKEN | Not reproduced | `CodeEditor.Receive` |
| S1 Run after a macro disposed the editor locks both windows | TAKEN | Reproduced: it crashed | Early return in `Form1.RunMacro`; driver, also that the window closes and the copy stays |
| S2 Comparing clocks | TAKEN | The order of the messages says the same without a clock, and with less code. No press right after a run was lost in five tries | `IgnoreEarlierKeys`; driver |
| S3 `.part` left behind when making the copy fails | TAKEN | Not tried | `RecoveryCopy.Create` |
| S3, second part: renaming an open file on a redirected profile | ACCEPTED-RISK | Unverified. If it fails, Woord says so and does not run the macro, so nothing is lost | |
| A1 A page that hangs or does not load | ACCEPTED-RISK | Nothing is lost: closing the window still offers to save. A page that does not load means that files of Woord are missing | |

## Fixed after the last review

These fixes were read by no reviewer. They touch `CodeEditor.cs`, `editor.js`, `MacroForm.cs`, `RecoveryCopy.cs` and `Form1.Macros.cs`, about 40
lines. Martin can see one of them: Run after a macro that closed the document gives a message.
