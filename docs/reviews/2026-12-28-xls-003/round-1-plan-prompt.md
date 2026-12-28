REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or
appsettings.Local.json, and never open anything in %APPDATA%\Woord (settings.json holds real API keys, Recovery may hold documents).

You review a plan, before any code, for Woord, a DevExpress 26.2.3 WinForms word processor and spreadsheet on .NET 10, Windows only, single user.
Repo: C:\Projects\Woord, branch master. The plan is docs/plans/2026-12-28-excel-source.md. Files it touches: Woord/MailMerge/MergeSource.cs,
Woord/MailMerge/DataSourceForm.cs, Woord/Form1.Data.cs, Woord/Woord.csproj, Woord.Tests/DataTests.cs. What it builds on: D5, D8, D13 and D15 in
docs/design.md, Woord/SafeFile.cs, Woord/Sheets/SheetForm.cs, Woord/Ai/ChartNumbers.cs, Woord/Ai/DocumentTools.Table.cs. Other uncommitted files belong to
other changes: leave them out.

DevExpress source: C:\Program Files\DevExpress 26.2\Components\Sources\Win. The section Measured is measured; do not re-raise it without a case
from the source.

Accepted, do not report: the whole sheet counts, no ranges; no workbooks with a password; hidden rows are read; the workbook is saved first and then opened.

Scope: records that are wrong or missing without the user being told; a file of the user that gets damaged; the user being told the wrong thing;
something that worked and no longer does. Not wanted: style, naming, praise, wishes. An empty findings list is the right answer when the plan is
sound; do not pad.

Answer these:

1. Reading: merged cells, a title above the table, formulas that were never calculated, dates in the 1904 system, a sheet with only a header row, a chart
   sheet, columns whose type differs per row. Which of these gives wrong records without a word?
2. The rule for what is read as shown and what as a value: which common format goes wrong in a mail merge, in ChartNumbers.ReadColumn or in the table of
   DocumentTools.Table.cs? Think of percentages, currency, phone numbers and postal codes.
3. The window: which behaviour of DataSourceForm (Store, ShowKind, busy, preview on change) goes wrong with a third panel and a list of sheets that has
   to be read from the file?
4. As Workbook: values that Worksheet.Import leaves out or changes, the target being a file that is open in Woord or in Excel, a name without .xlsx.
5. The new package next to DevExpress.Win.Design and DevExpress.Docs.Pdf 26.2.3: a conflict of assemblies or types, or a different result for the PDF code?
6. Last: every ASSUMPTION the plan depends on; name the test that proves it, or say none exists.

Per finding: BLOCKING (data loss, or a wrong claim the plan rests on), SHOULD-FIX or ACCEPTED-RISK; the file and line; the concrete input that goes
wrong; a fix; VERIFIED or ASSUMPTION. Be economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
