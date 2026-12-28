REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or
appsettings.Local.json, and never open anything in %APPDATA%\Woord (settings.json holds real API keys, Recovery may hold documents).

You review a change in Woord, a DevExpress 26.2.3 WinForms word processor on .NET 10, Windows only, single user. Repo: C:\Projects\Woord,
branch master, uncommitted. The change is docs/reviews/2026-12-28-data-001/round-2.diff. The main files are Woord/Form1.Data.cs,
Woord/Ai/DocumentTools.Table.cs, Woord/MailMerge/DataSourceForm.cs, Woord/MailMerge/MergeSource.cs, Woord/AppSettings.cs and
Woord.Tests/DataTests.cs.

What it does: a Data page in the ribbon with a list of named sources (CSV or a database query), and the records of the chosen source as a table in
the document. The plan is docs/plans/2026-12-28-data-tab.md; your findings on it and what was done with each are in
docs/reviews/2026-12-28-data-001/round-1-plan-out.md and round-1-plan-decisions.md. Decided by the user: no refreshing of data in a document.
Two windows that edit the list at the same time are an accepted risk.

DevExpress source: C:\Program Files\DevExpress 26.2\Components\Sources\Win.

Scope: lost sources or connection strings, records under the name of another source, a query that runs without being asked for, a crash or a window
that stays disabled, a damaged document, more than one step in Undo, a regression in the mail merge. Not wanted: style, naming, praise, wishes. An
empty findings list is the right answer when the change is sound; do not pad.

Answer these:

1. Per finding F1 to F19 of round 1: FIXED, NOT-FIXED or REGRESSED, with the line that shows it. One line each.
2. Form1.Data.cs: choosing in the list while the ribbon still has the editor open; the same source chosen again after a failure; ReloadSettings inside
   ShowingEditor; LoadSource while something else is busy; closing the window while reading.
3. DataSourceForm: every order of events in ShowList, ShowCurrent, Store, Accept and Run that could write the fields of one source into another, lose
   a source, or leave controls disabled.
4. DocumentTools.InsertTable: positions after an insert, a caret in the last cell, in a header or a text box, in an empty document; an exception
   halfway, after BeginUpdate of the table and of the document.
5. Do the tests exercise the real path? Name what is only tested by way of a shortcut.
6. Last: every ASSUMPTION the change depends on; name the test that proves it, or say none exists.

Per finding: BLOCKING, SHOULD-FIX or ACCEPTED-RISK; the file and line; the concrete input that goes wrong; a fix; VERIFIED or ASSUMPTION.
Be economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
