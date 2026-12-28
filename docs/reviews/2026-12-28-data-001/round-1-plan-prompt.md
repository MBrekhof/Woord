REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or
appsettings.Local.json, and never open anything in %APPDATA%\Woord (settings.json holds real API keys, Recovery may hold documents).

You review a plan, before any code, for Woord, a DevExpress 26.2.3 WinForms word processor on .NET 10, Windows only, single user. Repo:
C:\Projects\Woord, branch master. The plan is docs/plans/2026-12-28-data-tab.md. Files it touches: Woord/AppSettings.cs,
Woord/MailMerge/MergeSource.cs, Woord/MailMerge/DataSourceForm.cs, Woord/Form1.MailMerge.cs, a new Woord/Form1.Data.cs, Woord/Form1.cs,
Woord/Ai/DocumentTools*.cs (only texts), Woord.Tests/MailMergeTests.cs. Examples in the repo for a window with a list: Woord/Ai/AiSettingsForm.cs,
and for settings that are saved as a whole list: Form1.Ai.cs (ReloadSettings, ShowAiSettings). Background: docs/design.md, D5 and D11.
DevExpress source: C:\Program Files\DevExpress 26.2\Components\Sources\Win\DevExpress.XtraRichEdit.

There is no earlier round and no assumption register in this repo. The section Measured is measured; do not re-raise it without a case from the
source.

Accepted, do not report: connection strings are plain text in the settings file; an older version drops the list; no refresh of inserted
data; the window reads on the UI thread nothing, but a table is inserted on it (about a second).

Scope: settings or data that get lost or mixed up; records of one source used under the name of another; an insert that damages the document or
is not one step in Undo; a query that runs when the user did not ask for it; the user being told the wrong thing. Not wanted: style, naming,
praise, features deferred to later cards. An empty findings list is the right answer when the plan is sound; do not pad.

Answer these:

1. There is no earlier round: write none.
2. Taking over MergeSource: every order of loading, updating and saving by several windows (AppSettings.Load, Update, Save, InTurn). When is the old
   source lost, or taken over twice?
3. The window with the list on top of the present DataSourceForm: which existing behaviour (preview on change, busy, closing during a read, the
   default button) goes wrong once the selected source can change?
4. The list in the ribbon and RunBusy, the mail merge options and a document that shows merged data: what happens to ActiveRecord,
   ViewMergedData, Modified and the chat while the records are being replaced, and after a failure or Cancel?
5. Inserting the table: caret in a cell, a header, a text box, a merge field, a protected or read-only document, a selection, the end of the
   document, track changes. What does Tables.Create do in each, and what does the existing code of the chat tools (DocumentTools) do there?
6. Last: every ASSUMPTION the plan depends on; name the test that proves it, or say none exists.

Per finding: BLOCKING (data loss, or a wrong claim the plan rests on), SHOULD-FIX or ACCEPTED-RISK; the file and line; the concrete input
that goes wrong; a fix; VERIFIED or ASSUMPTION. Write findings as soon as you have them; be economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
