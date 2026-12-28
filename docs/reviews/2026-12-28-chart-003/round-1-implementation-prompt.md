REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or appsettings.Local.json, and never open
anything in %APPDATA%\Woord (settings.json holds real API keys, Recovery may hold documents).

You review a small change in Woord, a DevExpress 26.2.3 WinForms word processor on .NET 10. Repo: C:\Projects\Woord, uncommitted. Only: git diff -- Woord/Ai/WordChart.cs
Woord.Tests/ChartToolsTests.cs. Other uncommitted files belong to another change.

What it does: a column, bar or area chart that Woord makes or changes gets a value axis that starts at 0, unless there are negative values. DevExpress by itself starts just below the
lowest value when all values are close together, and then 23 looks twice as much as 20. A line or scatter keeps the automatic start.

Answer these, with DevExpress source where needed (C:\Program Files\DevExpress 26.2\Components\Sources\Win\DevExpress.XtraSpreadsheet):

1. Is the last value axis of PrimaryAxes the right one for every type in Types, also for a bar chart and a scatter, and after ChangeType? What with a secondary axis?
2. Which chart that someone made in Word and that change_chart changes becomes wrong through this: stacked or 100% columns, a logarithmic axis, a maximum below 0, an axis in reverse order, values that
   are not in a range?
3. Can setting AutoMin or Min throw, or write a file that Word finds damaged?

Per finding: BLOCKING, SHOULD-FIX or ACCEPTED-RISK; the file and line; the concrete input that goes wrong; a fix; VERIFIED or ASSUMPTION. An empty findings list is the right answer when the
change is sound; do not pad. Be economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
