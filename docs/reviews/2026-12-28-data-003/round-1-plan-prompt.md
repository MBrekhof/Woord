REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or
appsettings.Local.json, and never open anything in %APPDATA%\Woord (settings.json holds real API keys, Recovery may hold documents).

You review a plan, before any code, for Woord, a DevExpress 26.2.3 WinForms word processor on .NET 10, Windows only, single user. Repo:
C:\Projects\Woord, branch master. The plan is docs/plans/2026-12-28-xaf-source.md. Files it touches: Woord/MailMerge/MergeSource.cs,
Woord/MailMerge/DataSourceForm.cs, a new Woord/MailMerge/XafApi.cs, Woord/Form1.Data.cs, Woord/Form1.Ai.cs (DatabasesForChat), Woord/AppSettings.cs
(comment). What uses the records: Woord/Ai/DocumentTools.Table.cs, Woord/Ai/ChartNumbers.cs, Woord/MailMerge/ExcelFile.cs, Woord/Form1.MailMerge.cs.
An example in the repo of a careful web client: Woord/Photos/Openverse.cs. Background: docs/design.md, D15 and D19.

There is no earlier round and no assumption register in this repo. The section Measured is measured; do not re-raise it without a case from a source.

Accepted, do not report: the password is plain text in the settings file (decided by the user); only XAF with its JWT login; an older version does not know the
new kind; two windows that edit the list at the same time.

Scope: a password or token that goes to the wrong place or into a message; records that are missing, doubled or wrong without the user being told; records under the
name of another source; a login that is tried more than once by itself; a window that stays disabled. Not wanted: style, naming, praise, features deferred to later
cards. An empty findings list is the right answer when the plan is sound; do not pad.

Answer these:

1. There is no earlier round: write none.
2. The address, the redirects and the next link: give an address or an answer of a server with which the password or the token goes to another server, or with which
   following only the query of the next link reads the wrong records.
3. Turning JSON into columns and values: give an answer of an XAF Web API (EF Core or XPO) with which a value ends up wrong, in the wrong column, or lost. Look at how the code that uses
   the records treats long, decimal, double, DateTime and empty values.
4. The window: which existing behaviour of DataSourceForm (Store, ShowCurrent, ShowKind, Run, the list of sheets, Add) goes wrong with a third panel whose list needs a login?
5. Every place in the code that treats a source that is not a file as a SQL database. Is one missing in the plan?
6. Last: every ASSUMPTION the plan depends on; name the test that proves it, or say none exists.

Per finding: BLOCKING (a leak, data loss, or a wrong claim the plan rests on), SHOULD-FIX or ACCEPTED-RISK; the file and line; the concrete input that goes wrong; a
fix; VERIFIED or ASSUMPTION. Write findings as soon as you have them; be economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
