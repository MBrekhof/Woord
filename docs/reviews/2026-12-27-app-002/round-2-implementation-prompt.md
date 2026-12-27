REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or
appsettings.Local.json, and never open anything in %APPDATA%\Woord (settings.json holds real API keys, Recovery may hold documents).

You review the implementation of autosave in Woord, a DevExpress 26.2.3 WinForms word processor with an Excel window, on .NET 10, Windows
only, single user. Repo: C:\Projects\Woord, branch master, uncommitted. The change is docs/reviews/2026-12-27-app-002/round-2.diff; the files
are Woord/Autosave.cs, Woord/RecoveryCopy.cs (moved from Woord/Macros), Woord/Form1.cs, Woord/Form1.Macros.cs, Woord/Program.cs,
Woord/Sheets/SheetForm.cs, Woord.Tests/AutosaveTests.cs, Woord.Tests/MacroTests.cs, Woord.Tests/McpTests.cs.

Plan: docs/plans/2026-12-27-autosave.md, revised after round 1.
DevExpress source: C:\Program Files\DevExpress 26.2\Components\Sources\Win. Start with
DevExpress.XtraRichEdit\DevExpress.RichEdit.Core\InnerRichEditControl\InnerRichEditDocumentServer.cs (SaveDocumentCore, OnModifiedChanged) and
the OpenXmlExporter and XlsmExporter of DevExpress.XtraSpreadsheet\DevExpress.Spreadsheet.Core.

Earlier round: round-1-plan-out.md and round-1-plan-decisions.md in docs/reviews/2026-12-27-app-002.

No assumption register in this repo; the section Measured in the plan is measured, do not re-raise it without a case from the source.

Accepted for now, do not report (unless this change makes one worse; then say how): up to a minute of work is lost, and what is being typed in
a cell; the window stands still while a large document is written; the copies are not encrypted unless the document is; Save As PDF in the
Word window counts as saved (card PDF-003); a crash between making the new copy and deleting the old one offers the same document twice; the
short moment between letting go of a copy and the other window holding it; unfinished IME text.

Scope: a way in which unsaved work is lost although a copy should be there; a copy that is removed too early or never; a background copy that
changes, disturbs or damages the open document; the user being told or asked the wrong thing. Not wanted: style, naming, praise, features
deferred to later cards. An empty findings list is the right answer when the change is sound; do not pad.

Answer these:

1. For each finding of the earlier round: FIXED / NOT FIXED / OBSOLETE, with evidence (file:line or the test that proves it). Is that test
   real and does it exercise that path?
2. Autosave.cs: go through the states changed, paused, released, mayGo and copy. Which order of Look, Changed, Keep, Own, Pause, Resume,
   MayGo, Release and FormClosed deletes the last copy while the work is not saved, or leaves one behind after it was?
3. The direct exporters in SheetForm.TakeSnapshot against what SaveDocument does before and after them: what does the copy miss, or which
   state of the open workbook changes? The same for SaveDocumentCore in Form1.TakeSnapshot.
4. SheetForm.OpenRecovered finishes in a BeginInvoke: what can happen in between or after it? Is there a load after which the control does not
   say so, or says so later?
5. Form1.RunMacro: every way out. Is the copy right after each, and is a macro still impossible to run twice at the same time?
6. Last: every ASSUMPTION the change depends on; name the test that proves it, or say none exists.

Per finding: BLOCKING (data loss, or a wrong claim the design rests on), SHOULD-FIX or ACCEPTED-RISK; the file and line; the concrete input
that goes wrong; a fix; VERIFIED or ASSUMPTION. Write findings as soon as you have them; be economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
