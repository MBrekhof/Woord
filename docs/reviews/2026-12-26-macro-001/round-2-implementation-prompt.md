REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or
appsettings.Local.json, and never open %APPDATA%\Woord\settings.json (it holds a real API key).

You review the implementation of C# macros in Woord, a DevExpress 26.2.3 WinForms word processor on .NET 10 for a single user (an
experienced XAF/.NET developer). Repo: C:\Projects\woord, branch feature/macros, not committed yet: `git diff` shows the changed
files, the new ones are listed here.

New: Woord/Macros/Macro.cs, EditorLocks.cs, MacroFiles.cs, RecoveryCopy.cs, CodeEditor.cs, MacroForm.cs, MacroTool.cs,
Woord/Macros/Monaco/index.html and editor.js (the folder vs beside them is Monaco 0.58.0 as published, skip it),
Woord/Form1.Macros.cs, Woord.Tests/MacroTests.cs.
Changed: Woord/Form1.cs, Woord/Form1.Ai.cs, Woord/Ai/ChatPanel.cs, Woord/Program.cs, Woord/Woord.csproj, Woord.Tests/McpTests.cs.
For context: Woord/Form1.MailMerge.cs, Woord/Ai/DocumentTools.cs, Woord/AppSettings.cs.
DevExpress source: C:\Program Files\DevExpress 26.2\Components\Sources\Win (DevExpress.XtraRichEdit, DevExpress.Office).

Design: D10 in docs/design.md. Plan: docs/plans/2026-12-26-macros.md; where they differ, the design wins.
Earlier round: docs/reviews/2026-12-26-macro-001/round-1-plan-out.md and round-1-plan-decisions.md. There is no assumption register.

Accepted, do not report unless the code makes it worse: C# scripts with full rights and no sandbox; macros as files of the user,
never in documents; the chat may write a macro but not run it; tasks that outlive a run; an endless loop can only be ended by
ending Woord; what D10 leaves out.

Scope: loss of the user's document or macro, an editor that no longer works after a macro, code that runs or a file that is
overwritten without the user pressing Run or Save, and code that does not do what the design says. Not wanted: style, naming, praise,
features. An empty findings list is the right answer when the change is sound; do not pad.

Answer these:

1. For each finding of round 1 that was taken: FIXED / NOT FIXED / OBSOLETE, with evidence (file:line or the test that proves it). Is
   that test real, and does it exercise that path?
2. Form1.RunMacro: follow every path (compile error, no recovery copy, exception, replaced document with Yes and with No, broken
   editor, window disposed, macro that awaits). Is `busy`, the message filter, the recovery copy and `Modified` right at the end of each?
3. Application.DoEvents before the filter is removed: what can it start that should not start there?
4. RecoveryCopy with several Woord processes: can one process delete, offer or lose the copy of another? What about the moment between
   the rename and the claim?
5. MacroForm: is there an order of Open, Propose, Show, Save, Run and closing in which code of the user is lost, or in which other code
   runs than what is on the screen?
6. CodeEditor: what if the browser process fails, the page loads again, or a message comes in after the window is gone?
7. Last: every ASSUMPTION the design depends on; name the test that proves it, or say none exists.

Per finding: BLOCKING (data loss, code running without consent, or a wrong claim the design rests on), SHOULD-FIX or ACCEPTED-RISK;
the file and line; the concrete input that goes wrong; a fix; VERIFIED or ASSUMPTION. Write findings as soon as you have them; be
economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
