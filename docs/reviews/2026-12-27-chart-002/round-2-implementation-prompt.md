REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or
appsettings.Local.json, and never open %APPDATA%\Woord\settings.json (it holds a real API key).

You review the implementation of charts through the chat in Woord, a DevExpress 26.2.3 WinForms word processor on .NET 10 for a single
user. Repo: C:\Projects\woord, branch master, uncommitted. The change is docs/reviews/2026-12-27-chart-002/round-2.diff; the files are
Woord/Ai/ChartNumbers.cs, Woord/Ai/WordChart.cs, Woord/Ai/DocumentTools.Charts.cs, Woord/Ai/DocumentTools.cs, Woord/Form1.Ai.cs,
Woord.Tests/ChartNumbersTests.cs, Woord.Tests/ChartToolsTests.cs, Woord.Tests/DocumentToolsTests.cs.

Plan: docs/plans/2026-12-27-charts.md; its section Changes after review round 1 overrides the rest. Design:
docs/plans/2026-12-27-charts-design.md.
DevExpress source: C:\Program Files\DevExpress 26.2\Components\Sources\Win.

Earlier round: round-1-plan-out.md and round-1-plan-decisions.md in docs/reviews/2026-12-27-chart-002.

No assumption register in this repo; the section Measured in the plan is measured, do not re-raise it without a case from the source.

Accepted for now, do not report (unless this change makes one worse; then say how): the merged record that is showing reaches the model
(card AI-004); links to Excel files and style parts of Word 2013 are lost on saving (CHART-001); a bookmark over text plus chart ends
before the chart after a change; formatting of a single slice moves up; the model can learn whether a name exists by asking to leave it
out; a chart may be wider than its table cell; charts inside a group or canvas are not seen.

Decided by the owner, do not report: a real Word chart made through the chat; numbers from the document pass through the model; rows of the
CSV or database do not go to the provider, column names and counts do; no refresh; seven types; no window to edit data.

Scope: a wrong number in a chart without a message; a value, group name or label of the CSV or database in an answer of a tool; loss of
the document or of a change; a change that Undo does not take back; behaviour of insert_text, read_document or read_selection that
changed for documents without charts. Not wanted: style, naming, praise, features deferred to later cards. An empty findings list is the
right answer when the change is sound; do not pad.

Answer these:

1. For each finding of the earlier round: FIXED / NOT FIXED / OBSOLETE, with evidence (file:line or the test that proves it). Is that test
   real and does it exercise that path?
2. ChartNumbers.FromRecords and its Reader: which column gives wrong numbers without the note about two ways of reading? Check the
   order of the three readers and the test for doubt.
3. FromTable: which table that a model would plausibly write is read wrongly instead of refused (missing outer pipes, an empty first
   cell, a label of dashes, escaped pipes)?
4. WordChart.LeaveOut and Layout: which chart passes the checks and still loses or keeps the wrong numbers? Is the order in which series,
   columns and rows are removed right?
5. DocumentTools.Insert and Edit: what is left in the document when an exception comes at any point? Can editor.Undo there take back
   something of the user? Do positions stay right with tracked changes on, in a table and next to a field?
6. Which answer or exception text can still hold a value of the records? Consider the binding of arguments and errors outside the
   method Chart as well.
7. Last: every ASSUMPTION the design depends on: name the test that proves it, or say none exists.

Per finding: BLOCKING (a leak, data loss, a silently wrong number, or a wrong claim the design rests on), SHOULD-FIX or ACCEPTED-RISK; the
file and line; the concrete input that goes wrong; a fix; VERIFIED or ASSUMPTION. Write findings as soon as you have them; be
economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
