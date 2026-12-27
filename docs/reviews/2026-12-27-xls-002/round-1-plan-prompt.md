REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or
appsettings.Local.json, and never open %APPDATA%\Woord\settings.json (it holds real API keys).

You review a plan, before any code, for Woord, a DevExpress 26.2.3 WinForms word processor with an Excel window, on .NET 10, Windows only,
single user. Repo: C:\Projects\Woord, branch master. The plan is docs/plans/2026-12-27-safe-save.md. Files it touches: Woord/Form1.cs,
Woord/Sheets/SheetForm.cs, Woord/MailMerge/MergeOutput.cs, and a new Woord/SafeFile.cs. Two failing tests exist already:
Woord.Tests/SafeFileTests.cs and Woord.Tests/SheetFormTests.cs (Woord.Tests/McpTests.cs has the --failing-save entry).
DevExpress source: C:\Program Files\DevExpress 26.2\Components\Sources\Win. Start with
DevExpress.XtraRichEdit\DevExpress.RichEdit.Core\InnerRichEditControl\InnerRichEditDocumentServer.cs (SaveDocumentToFile),
InnerRichEditControl.cs (ExportDocumentCore, SaveDocument),
DevExpress.XtraSpreadsheet\DevExpress.Spreadsheet.Core\InnerSpreadsheetControl\InnerSpreadsheetDocumentServer.cs and InnerSpreadsheetControl.cs,
DevExpress.Office\DevExpress.Office.Core\DocumentFormats\Export\ExportHelper.cs.

There is no earlier round and no assumption register in this repo. The section Measured in the plan is measured; do not re-raise it without a
case from the source.

Accepted for now, do not report: a macro that saves by itself; pictures beside an HTML file are written in place; no autosave (card APP-002);
a hard link becomes a file of its own.

Scope: a way in which the old file or the open document is lost, or in which Woord says saved when it is not; a save that works today and
would stop working (network shares, OneDrive, read-only, protected or encrypted files, every format in the Save As dialog); what the user
is told. Not wanted: style, naming, praise, features deferred to later cards. An empty findings list is the right answer when the plan is
sound; do not pad.

Answer these:

1. There is no earlier round: write none.
2. File.Replace without a backup: which failures leave the target gone or under another name, and does the plan recover from each? Is the
   order (Replace, then copy into the opened target) right, and when is it worse than what the control does today?
3. The control writes to a temporary name and the real name is put back: what in DevExpress reads the file name or format during or after
   the save (events, document properties, FILENAME fields, encryption, the clipboard, recent files, HTML pictures and styles), and what
   goes wrong with the temporary name in it? Go through both controls.
4. InvokeExportDialog called from outside: is anything in ExportDocumentCore or SaveDocumentAsEx missed (cursor, restrictions, services,
   CanSaveToCurrentFileName, an undefined format)?
5. Which other ways to save in either window still go past this (backstage, shortcuts, other commands, the AI behaviours)?
6. Last: every ASSUMPTION the plan depends on; name the test that proves it, or say none exists.

Per finding: BLOCKING (data loss, or a wrong claim the plan rests on), SHOULD-FIX or ACCEPTED-RISK; the file and line; the concrete input
that goes wrong; a fix; VERIFIED or ASSUMPTION. Write findings as soon as you have them; be economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
