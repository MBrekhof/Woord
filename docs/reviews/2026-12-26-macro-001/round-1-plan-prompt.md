REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or
appsettings.Local.json, and never open %APPDATA%\Woord\settings.json (it holds a real API key).

You review the plan for C# macros in Woord, a DevExpress 26.2.3 WinForms word processor on .NET 10 for a single user (an experienced
XAF/.NET developer). Repo: C:\Projects\woord, branch feature/macros (nothing is implemented yet).

Read: docs/plans/2026-12-26-macros.md (the plan), D10 in docs/design.md (the design), then Woord/Form1.cs, Woord/Form1.Ai.cs,
Woord/Form1.MailMerge.cs, Woord/Ai/ChatPanel.cs, Woord/Ai/DocumentTools.cs, Woord/AppSettings.cs, Woord/Program.cs.
DevExpress source: C:\Program Files\DevExpress 26.2\Components\Sources\Win (DevExpress.XtraRichEdit, DevExpress.Office).
NuGet cache: C:\Users\marti\.nuget\packages.

First round: no earlier findings, no assumption register.

Decided by the owner, do not report: C# scripts with full rights and no sandbox; macros as files of the user, never in documents;
the chat may write a macro but not run it; Monaco in WebView2; one undo step per run; a recovery copy before each run; what is left out.

Scope: what will not work as written against this code, what loses the user's document or macro, and any way in which text in a
document or an answer of the model gets code to run, a file overwritten or a network address contacted without the user pressing
Run. Not wanted: style, naming, praise, more abstraction, features. An empty findings list is the right answer when the plan is
sound; do not pad.

Answer these:

1. Findings of earlier rounds: none, skip.
2. EditorLocks: is restoring the three counters in the order given correct against the DevExpress source? Which case is missed, for
   example a macro that replaces the document, or awaits while other events run?
3. RunBusy disables the editor and the ribbon during a run. What can still change the document, close the window or start a second
   run, seen from the actual code? What about a macro that awaits, or shows a dialog?
4. Recovery: is there a moment in which the only copy of the document is lost, or in which a copy is offered that should not be?
   Consider several Woord processes, a crash while writing, and the copy that was opened but not yet saved.
5. write_macro: can compiling alone (without running) read files or contact a network address in another way than #r and #load?
   Can the model swap the code in the macro window between the user reading it and pressing Run?
6. Closing: the macro window is owned by the document window and not modal. Do the questions about unsaved code and the unsaved
   document come in an order that can lose either?
7. Last: every ASSUMPTION the plan depends on; name the test that proves it, or say none exists.

Per finding: BLOCKING (data loss, code running without consent, or a wrong claim the plan rests on), SHOULD-FIX or ACCEPTED-RISK; the
file and line; the concrete input that goes wrong; a fix; VERIFIED or ASSUMPTION. Write findings as soon as you have them; be
economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
