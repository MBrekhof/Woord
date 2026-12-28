REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or
appsettings.Local.json, and never open anything in %APPDATA%\Woord (settings.json holds real API keys, Recovery may hold documents).

You review a change in Woord, a DevExpress 26.2.3 WinForms word processor on .NET 10, Windows only, single user. Repo: C:\Projects\Woord,
branch master, uncommitted. The change is docs/reviews/2026-12-28-data-003/round-2.diff. The main files are Woord/MailMerge/XafApi.cs (new),
Woord/MailMerge/MergeSource.cs, Woord/MailMerge/DataSourceForm.cs and Woord.Tests/XafTests.cs (new).

What it does: an XAF application as data source: a login at its Web API, and the records of one entity by OData. The plan is
docs/plans/2026-12-28-xaf-source.md; its section Measured is measured on a real XAF Web API. Your findings on the plan and what was done with each are in
docs/reviews/2026-12-28-data-003/round-1-plan-out.md and round-1-plan-decisions.md. There F1 to F14 number your findings in their order.

There is no assumption register in this repo. All tests pass, and the change was tried against the MainDemo of DevExpress 26.2.3 (EF Core).

Accepted, do not report (unless this change makes it worse; then say how): the password is plain text in the settings file (decided by the user); only XAF with its JWT login; an
older version does not know the new kind; binary fields arrive as text; the whole answer is read when a server refuses $top; two windows that edit the list at the same time;
http is allowed, with a note in the window.

Scope: a password or token that goes to the wrong place or into a message; records that are missing, doubled or wrong without the user being told; records under the
name of another source; a login that is tried more than once by itself; a window that stays disabled; a crash; a regression in the other kinds of source. Not wanted: style, naming,
praise, wishes. An empty findings list is the right answer when the change is sound; do not pad.

Answer these:

1. Per finding F1 to F14 of round 1: FIXED, NOT-FIXED or OBSOLETE, with the line or the test that shows it. One line each. Is that test real, and does it exercise that path?
2. XafApi: Root, Send, LoginAsync and the loop over the pages in ReadAsync: an address, answer or link with which something goes to another server, a message holds a secret, or
   records are missing or doubled without an error.
3. XafApi.Options and the regular expressions: a filter that a user could type and that arrives in another form; an expression that takes very long on some input.
4. XafApi.Records: an answer with which a value is lost, lands in the wrong column or gets the wrong value; an exception that is not a message for the user.
5. DataSourceForm: every order of events (typing, switching, opening the list, closing the window while signing in, Add, Remove, another kind and back) in which the fields of one source end
   up in another, a password stays behind or gets lost, a preview belongs to another entity, or the window signs in without being asked.
6. Last: every ASSUMPTION the change depends on; name the test that proves it, or say none exists.

Per finding: BLOCKING (a leak, data loss, wrong records without a word), SHOULD-FIX or ACCEPTED-RISK; the file and line; the concrete input that goes wrong; a fix; VERIFIED or ASSUMPTION.
Write findings as soon as you have them; be economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
