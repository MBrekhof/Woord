REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or
appsettings.Local.json, and never open anything in %APPDATA%\Woord (settings.json holds real API keys, Recovery may hold documents).

You review a change in Woord, a DevExpress 26.2.3 WinForms word processor on .NET 10, Windows only, single user. Repo: C:\Projects\Woord, branch
master, uncommitted. The change is docs/reviews/2026-12-28-xls-003/round-2.diff, with the new files Woord/MailMerge/ExcelFile.cs and
Woord.Tests/ExcelFileTests.cs in it.

What it does: a sheet of an Excel file can be a source on the Data page, and As Workbook saves the loaded records as a workbook and opens it. The plan is
docs/plans/2026-12-28-excel-source.md; your findings on it and what was done with each are in round-1-plan-out.md and round-1-plan-decisions.md in the
same folder. Known and accepted: the whole sheet counts, no ranges; percentages and amounts are read as plain numbers; text that looks like a number
stays text in As Workbook; two windows of Woord with the same file.

DevExpress source: C:\Program Files\DevExpress 26.2\Components\Sources\Win\DevExpress.XtraSpreadsheet and DevExpress.Docs.

Scope: records that are wrong or missing without a word; a value that changes on the way to the workbook; data loss in the file that is written; a window
that hangs, stays disabled or loses a source; a regression for CSV and database sources. Not wanted: style, naming, praise, wishes, contrived input. An
empty findings list is the right answer when the change is sound; do not pad.

Answer these:

1. Per finding F1 to F10 of round 1: FIXED, NOT-FIXED or REGRESSED, with the line that shows it. One line each.
2. ExcelFile.Read: is ExistingCells in the order of rows, for xlsx, xls and xlsb? Does GetDataRange or GetMergedRanges give something else than the code
   expects? Does Calculate change results that Excel had saved, and is that wrong?
3. The regular expressions Decoration, Time and Code: which format that Excel itself offers in its list goes the wrong way?
4. DataSourceForm: the events of kind, file and sheets that call each other. Can a source get the file or sheet of another one, or a preview start while
   the window is busy or closing? Is the async handler of QueryPopUp safe when the window closes?
5. SaveRecords: cancel, an error halfway, a second press, the window that closes while it writes.
6. Last: every ASSUMPTION the change depends on; name the test that proves it, or say none exists.

Per finding: BLOCKING, SHOULD-FIX or ACCEPTED-RISK; the file and line; the concrete input that goes wrong; a fix; VERIFIED or ASSUMPTION.
Be economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
