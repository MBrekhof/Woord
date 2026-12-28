REVIEW ONLY. No file changes, no state-changing git, no processes or builds, no connections to a database. Never open appsettings.Development.json or
appsettings.Local.json, and never open anything in %APPDATA%\Woord (settings.json holds real API keys, Recovery may hold documents).

You review a plan, before any code, for Woord: a DevExpress 26.2.3 WinForms word processor on .NET 10, Windows only, single user. Repo: C:\Projects\Woord,
branch master. The plan is docs/plans/2026-12-28-ask-your-data.md. The working tree also has the uncommitted card IMG-002 (Woord/Photos, Photo files); leave that out.

Decided by the user: the chat writes a query, the user reads it and presses Run, the answer becomes a table or chart, nothing runs before Run, and the provider sees names,
never rows. Under Choices of Claude are choices that the user can still turn around; report one only when it breaks something.

Read: Woord/MailMerge/MergeSource.cs, Woord/Ai/DocumentTools.cs, Woord/Ai/DocumentTools.Charts.cs, Woord/Ai/DocumentTools.Table.cs,
Woord/Ai/DocumentTools.Images.cs, Woord/Ai/ChartNumbers.cs, Woord/Ai/ImageForm.cs, Woord/Ai/ApprovalForm.cs, Woord/Form1.Ai.cs, Woord/Form1.Data.cs, and D3, D12, D15 and
D16 in docs/design.md.

Scope: a query of the chat that changes something in a database or on a server; a value from a record that reaches the provider; something that goes out without the user
knowing; a wrong answer that looks right; a window that hangs; a claim in the plan that is wrong. Not wanted: style, naming, praise, wishes, contrived input. An empty
findings list is the right answer when the plan is sound; do not pad.

Answer these:

1. PostgreSQL: does the server refuse two statements in one NpgsqlBatchCommand of Npgsql 10 without parameters, or does Npgsql split them? Can a single SELECT or WITH
   get out of SET TRANSACTION READ ONLY, for instance with set_config?
2. SQL Server: which single SELECT that ScriptDom accepts still changes something or reads outside the database? Which nodes have to be refused, and is a visitor enough?
3. SQLite: is Mode=ReadOnly enough with ATTACH, PRAGMA and a WAL database? What does it do to a connection string that has more settings?
4. The first word check: which normal queries does it refuse wrongly (a bracket in front, WITH in SQL Server after a semicolon, comments inside comments)?
5. Errors: can a message of the listed classes hold a value from a record? What do ChartNumbers.FromRecords and its report give away when they go to the chat?
6. The answer: columns of type decimal, date, NULL and a duplicate or empty name, in the table and in the chart. Does calculation none give what the user expects for groups?
7. The tools: a modal window while the chat waits, Stop, closing Woord, a source that was changed in another window between list_tables and Run.
8. Last: every ASSUMPTION the plan depends on; name the test that proves it, or say none exists.

Per finding: BLOCKING, SHOULD-FIX or ACCEPTED-RISK; the file and line; the concrete input that goes wrong; a fix; VERIFIED or ASSUMPTION.
Be economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
