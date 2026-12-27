REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or
appsettings.Local.json, and never open %APPDATA%\Woord\settings.json (it holds real API keys).

You review the implementation of a safe save in Woord, a DevExpress 26.2.3 WinForms word processor with an Excel window, on .NET 10, Windows
only, single user. Repo: C:\Projects\Woord, branch master, uncommitted. The change is docs/reviews/2026-12-27-xls-002/round-2.diff; the files
are Woord/SafeFile.cs, Woord/Form1.cs, Woord/Sheets/SheetForm.cs, Woord/MailMerge/MergeOutput.cs, Woord/Macros/EditorLocks.cs,
Woord.Tests/SafeFileTests.cs, Woord.Tests/SheetFormTests.cs, Woord.Tests/McpTests.cs.

Plan: docs/plans/2026-12-27-safe-save.md, revised after round 1.
DevExpress source: C:\Program Files\DevExpress 26.2\Components\Sources\Win. Start with
DevExpress.XtraRichEdit\DevExpress.RichEdit.Core\InnerRichEditControl\InnerRichEditDocumentServer.cs (SaveDocumentToFile) and
DevExpress.XtraSpreadsheet\DevExpress.Spreadsheet.Core\InnerSpreadsheetControl\InnerSpreadsheetDocumentServer.cs (SaveDocument).

Earlier round: round-1-plan-out.md and round-1-plan-decisions.md in docs/reviews/2026-12-27-xls-002.

No assumption register in this repo; the section Measured in the plan is measured, do not re-raise it without a case from the source. Also
measured since, in the real windows: Save of a new document, cancelling the dialog, Save As to RTF and to PDF, a target that another process
holds open (a message, the title keeps its star, the next save works), Save of a template (asks for a name).

Accepted for now, do not report (unless this change makes one worse; then say how): a macro that saves by itself; pictures beside an HTML
file are written in place; no autosave (card APP-002); a hard link becomes a file of its own; exports from Print Preview; twice the room on
the disk during a save; OneDrive and network shares were not tried; the title of a PDF is now that of the document; Woord has no comment
pane, so its shortcuts do not count; a failed save still raises the revision number, as before.

Scope: a way in which the old file or the open document is lost, or in which Woord says saved when it is not; a save that worked before and
does not now; what the user is told. Not wanted: style, naming, praise, features deferred to later cards. An empty findings list is the
right answer when the change is sound; do not pad.

Answer these:

1. For each finding of the earlier round: FIXED / NOT FIXED / OBSOLETE, with evidence (file:line or the test that proves it). Is that test
   real and does it exercise that path?
2. SafeFile.Write: go through every point where an exception can come. At which one is the last whole copy deleted, is something left behind
   without the user knowing, or is the message wrong? Look at keep, the filter on it, and the state after a File.Replace that broke off.
3. SaveTo and SheetForm.Save against what DevExpress does in SaveDocumentToFile and SaveDocument: what is missing or in another order
   (events, options, Modified, encryption, a password, a format that closes or reads back the stream)?
4. Modified, the title and the current name after: a failure, a cancelled dialog, a copy as PDF or CSV, closing the window with Yes.
5. The mail merge: does one file per record still never replace a file, and does cancelling still leave nothing behind?
6. Last: every ASSUMPTION the change depends on; name the test that proves it, or say none exists.

Per finding: BLOCKING (data loss, or a wrong claim the design rests on), SHOULD-FIX or ACCEPTED-RISK; the file and line; the concrete input
that goes wrong; a fix; VERIFIED or ASSUMPTION. Write findings as soon as you have them; be economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
