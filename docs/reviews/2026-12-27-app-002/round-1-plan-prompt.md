REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or
appsettings.Local.json, and never open anything in %APPDATA%\Woord (settings.json holds real API keys, Recovery may hold documents).

You review a plan, before any code, for Woord, a DevExpress 26.2.3 WinForms word processor with an Excel window, on .NET 10, Windows only,
single user. Repo: C:\Projects\Woord, branch master. The plan is docs/plans/2026-12-27-autosave.md. Files it touches:
Woord/Macros/RecoveryCopy.cs (moves to Woord/), a new Woord/Autosave.cs, Woord/Form1.cs, Woord/Form1.Macros.cs, Woord/Program.cs,
Woord/Sheets/SheetForm.cs, Woord.Tests/MacroTests.cs, Woord.Tests/McpTests.cs, Woord.Tests/SheetFormTests.cs. Background: docs/design.md, D8, D10
and D13.
DevExpress source: C:\Program Files\DevExpress 26.2\Components\Sources\Win. Start with
DevExpress.XtraRichEdit\DevExpress.RichEdit.Core\InnerRichEditControl\InnerRichEditDocumentServer.cs (SaveDocumentCore, OnModifiedChanged),
DevExpress.XtraRichEdit\DevExpress.RichEdit.Core\DocumentModel\DocumentModel.cs and DocumentProperties.cs (OnSave),
DevExpress.XtraSpreadsheet\DevExpress.Spreadsheet.Core\InnerSpreadsheetControl\InnerSpreadsheetControl.cs (OnBeforeExport, DeactivateEditors)
and DocumentModel\Workbook\Workbook.cs.

There is no earlier round and no assumption register in this repo. The section Measured in the plan is measured in the real controls; do not
re-raise it without a case from the source.

Accepted for now, do not report: up to a minute of work is lost; the window stands still while a large document is written; the copies are not
encrypted unless the document is; Save As PDF in the Word window counts as saved (card PDF-003); a crash between making the new copy and
deleting the old one offers the same document twice; the copy is made on the UI thread.

Scope: a way in which unsaved work is lost although this plan says it is kept; a copy that is removed too early, or thrown away by another
window or another version; a background save that changes, disturbs or damages the open document or the work of the user; the user being asked
the wrong thing, or nothing. Not wanted: style, naming, praise, features deferred to later cards. An empty findings list is the right answer
when the plan is sound; do not pad.

Answer these:

1. There is no earlier round: write none.
2. Go through every way in which Modified becomes false or a document is replaced (Save, Save As, New, Open, a PDF, the mail merge browsing
   records, Undo, a macro, a chat tool, closing, Windows shutting down, Application.Exit after an unhandled exception). Is the copy removed
   when it should stay, or kept when it should go?
3. The timer runs whenever messages are pumped: during a modal dialog, an await, a drag, IME typing, a chat tool, a merge, RunBusy, a macro.
   At which moments does a background save in the Word window or the Excel window see a half-finished state, change something, or go wrong?
   Read what the export touches in the open model (fields, calculation, the clipboard, the selection, undo, events).
4. Pause, Resume, Keep and Release around a macro: every way out of Form1.RunMacro. Is the document from before the macro there after a freeze,
   a broken editor, an exception, a disposed window?
5. Offering and claiming: several copies, several windows starting at once, a copy of the other kind, /recover, a copy that cannot be
   opened or has a password. Where can a copy get lost or be deleted without the user choosing that?
6. Last: every ASSUMPTION the plan depends on; name the test that proves it, or say none exists.

Per finding: BLOCKING (data loss, or a wrong claim the plan rests on), SHOULD-FIX or ACCEPTED-RISK; the file and line; the concrete input
that goes wrong; a fix; VERIFIED or ASSUMPTION. Write findings as soon as you have them; be economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
