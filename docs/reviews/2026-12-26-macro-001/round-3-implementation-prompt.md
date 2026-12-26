REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or
appsettings.Local.json, and never open %APPDATA%\Woord\settings.json (it holds a real API key).

You review only the fixes that were made after the second review of C# macros in Woord, a DevExpress 26.2.3 WinForms word processor on
.NET 10 for a single user (an experienced XAF/.NET developer). Repo: C:\Projects\woord, branch feature/macros, commit 4eee4a8.

The fixes: docs/reviews/2026-12-26-macro-001/round-3-fixes.diff. That diff was made afterwards by undoing the fixes one by one, so
the old side is a reconstruction; the new side is the committed code, and that counts. Read the files whole where the diff is not enough:
Woord/Macros/CodeEditor.cs, MacroForm.cs, RecoveryCopy.cs, Macro.cs, Monaco/editor.js, Woord/Form1.Macros.cs, Woord/Form1.cs,
Woord.Tests/MacroTests.cs. Files under docs or README.md may change while you read; they are not part of this.
DevExpress source: C:\Program Files\DevExpress 26.2\Components\Sources\Win (DevExpress.XtraRichEdit, DevExpress.Office).

Design: D10 in docs/design.md. Earlier rounds, all in docs/reviews/2026-12-26-macro-001: round-1-plan-out.md, round-1-plan-decisions.md,
round-2-implementation-out.md, round-2-implementation-decisions.md. There is no assumption register.

Accepted, do not report unless a fix makes it worse: C# scripts with full rights and no sandbox; macros as files of the user, never in
documents; the chat may write a macro but not run it; tasks that outlive a run; an endless loop can only be ended by ending
Woord; typing in the code window during a run; what D10 leaves out; the part of S3 that was rejected, with its reason.

Scope: whether each fix does what the decisions file says, and what the fixes break: loss of the user's document or macro, a window
that stays locked or cannot be closed, Run or Save that no longer works, code that runs or a file that is overwritten without
the user pressing Run or Save. Not wanted: style, naming, praise, features, a second review of code that the fixes did not
touch. An empty findings list is the right answer when the fixes are sound; do not pad.

Answer these:

1. For each finding of round 2 (B1 to B4, S1 to S3, A1, the remark in answer 2): FIXED / NOT FIXED / OBSOLETE, with evidence (file:line or
   the test that proves it). Is that test real, and does it exercise that path?
2. MacroForm.Running and IgnoreEarlierKeys: is there a path on which Running stays true, or on which a key or button that the user pressed
   after a run is ignored?
3. Run and Save now go to the page and back. On which paths does nothing happen without the user being told?
4. CodeEditor.Ready: is it right through every order of navigation, ready message, crash of the page, crash of the browser and
   disposal? Can the text in the page be lost or replaced by an older text?
5. RecoveryCopy: is a rename with the file open, shared only for deletion, sound on NTFS, and also when Folder is on a network
   share or redirected profile? What is left behind when the rename fails?
6. OfferRecovery and OpenRecovered: is every claimed copy let go, deleted or kept on each path, also when an exception is thrown?
7. Last: every ASSUMPTION the fixes depend on; name the test that proves it, or say none exists.

Per finding: BLOCKING (data loss, code running without consent, or a wrong claim the design rests on), SHOULD-FIX or ACCEPTED-RISK;
the file and line; the concrete input that goes wrong; a fix; VERIFIED or ASSUMPTION. Write findings as soon as you have them; be
economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
