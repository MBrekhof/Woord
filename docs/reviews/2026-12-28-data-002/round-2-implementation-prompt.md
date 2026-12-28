REVIEW ONLY. No file changes, no state-changing git, no processes or builds, no connections to a database. Never open appsettings.Development.json or
appsettings.Local.json, and never open anything in %APPDATA%\Woord (settings.json holds real API keys, Recovery may hold documents).

You review a change in Woord, a DevExpress 26.2.3 WinForms word processor on .NET 10, Windows only, single user. Repo: C:\Projects\Woord, branch
master, uncommitted. The change is docs/reviews/2026-12-28-data-002/round-2.diff. New files: Woord/MailMerge/MergeSource.Ask.cs, Woord/Ai/DocumentTools.Query.cs,
Woord/Ai/QueryForm.cs, Woord.Tests/QueryTests.cs.

What it does: the chat writes a query for a database, the user reads and runs it, and the answer becomes a table or a chart. How it works is D19 in docs/design.md; your findings
on the plan and what was done with each are in round-1-plan-out.md and round-1-plan-decisions.md in the same folder. Known and accepted: functions of the database that do
something by themselves, the number of rows that the chat hears, another database on the same SQL Server, and a message box that does not close when Windows shuts down.

Measured on a real SQL Server 2025 (LocalDB) and PostgreSQL 17.7 with this code: SELECT 1; COMMIT; DROP TABLE, DELETE inside WITH, set_config, nextval, COPY TO, SELECT INTO, FOR UPDATE and
NEXT VALUE FOR are refused; the conversion error with a customer name stays in the window; Stop ends pg_sleep and a large join within a second; 5,000,000 rows stop at 1,001.

Scope: a query of the chat that changes something or writes a file; a value from a record that reaches the provider; names that go out without permission; a wrong answer that looks right; a
window that hangs or leaks; a regression for the Sources window, As Table, the mail merge and charts. Not wanted: style, naming, praise, wishes, contrived input. An empty findings list is
the right answer when the change is sound; do not pad.

Answer these:

1. Per finding F1 to F12 of round 1: FIXED, NOT-FIXED or REGRESSED, with the line that shows it. One line each.
2. SQLite: the authorizer and what runs after the records; views, virtual tables (FTS5, json_each) and functions that need another action code; the lifetime of the delegate; the
   interrupt after the connection is closed.
3. SQL Server: does the visitor see a table reference everywhere, also in a subquery of a SELECT list, a CTE, an ORDER BY or an APPLY? Which normal queries are refused wrongly?
4. PostgreSQL: the regular expression: input where it takes very long, or where it reads something else than the server.
5. What does the chat hear on every path of ListTables and AskData? Can an exception get out of them, also from OnUiThread?
6. QueryForm: Run, Stop, change the query, close, in any order. Can Insert ever give records of another query than the one on show?
7. The refactoring in MergeSource.cs (Connect, Read) and DocumentTools.Table.cs (Cells): is anything different for the user's own queries and As Table?
8. Last: every ASSUMPTION the change depends on; name the test that proves it, or say none exists.

Per finding: BLOCKING, SHOULD-FIX or ACCEPTED-RISK; the file and line; the concrete input that goes wrong; a fix; VERIFIED or ASSUMPTION.
Be economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
