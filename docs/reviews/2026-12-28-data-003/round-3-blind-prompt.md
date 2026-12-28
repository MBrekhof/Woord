REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or
appsettings.Local.json, and never open anything in %APPDATA%\Woord (settings.json holds real API keys, Recovery may hold documents).
This is a blind review: do not open anything in docs/reviews, docs/plans or SESSION_HANDOFF.md, and do not start other agents.

You review a change in Woord, a DevExpress 26.2.3 WinForms word processor on .NET 10, Windows only, single user. Repo: C:\Projects\Woord,
branch master. The change is commit f6a15f4. Read it with: git show f6a15f4 -- Woord Woord.Tests README.md docs/design.md
The main files are Woord/MailMerge/XafApi.cs (new), Woord/MailMerge/MergeSource.cs, Woord/MailMerge/DataSourceForm.cs and Woord.Tests/XafTests.cs (new).

What it does: an XAF application as data source: a login at its Web API (JWT), and the records of one entity by OData. The records go to the mail merge, charts and tables.
The design is D20 in docs/design.md. There is no assumption register in this repo.

Scope: a password or token that goes to the wrong place or into a message; records that are missing, doubled or wrong without the user being told; records under the
name of another source; a login that is tried more than once by itself; a window that stays disabled; a crash; a regression in the other kinds of source. Not wanted: style, naming,
praise, wishes. An empty findings list is the right answer when the change is sound; do not pad.

Answer these:

1. XafApi: Root, Send, LoginAsync, HasSecret and the loop over the pages in ReadAsync: an address, answer or link with which something goes to another server, a message or exception
   holds a secret, or records are missing or doubled without an error.
2. XafApi.Options and the regular expressions: a filter that a user could type and that arrives in another form; an expression that takes very long on some input.
3. XafApi.Records: an answer with which a value is lost, lands in the wrong column or gets the wrong value; an exception that is not a message for the user.
4. DataSourceForm: every order of events (typing, switching, opening the list, closing the window while signing in, Add, Remove, another kind and back) in which the fields of one source end
   up in another, a password stays behind or gets lost, a preview belongs to another entity, or the window signs in without being asked.
5. Where the password and the token end up besides XafApi: the settings file, the recovery files, the chat and its tools, macros, logs, error messages.
6. Last: every ASSUMPTION the change depends on; name the test that proves it, or say none exists.

Per finding: BLOCKING (a leak, data loss, wrong records without a word), SHOULD-FIX or ACCEPTED-RISK; the file and line; the concrete input that goes wrong; a fix; VERIFIED or ASSUMPTION.
Write findings as soon as you have them; be economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
