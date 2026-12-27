REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or
appsettings.Local.json, and never open %APPDATA%\Woord\settings.json (it holds a real API key).

You review the plan for charts through the chat in Woord, a DevExpress 26.2.3 WinForms word processor on .NET 10 for a single user.
Repo: C:\Projects\woord, branch master (nothing of this plan is implemented yet).

Read: docs/plans/2026-12-27-charts.md (the plan) and docs/plans/2026-12-27-charts-design.md (the design; the plan overrides it where they
differ), then Woord/Ai/DocumentTools.cs, Woord/Ai/ChatPanel.cs, Woord/Ai/Markdown.cs, Woord/Form1.Ai.cs, Woord/Form1.MailMerge.cs,
Woord/MailMerge/MergeSource.cs, Woord.Tests/DocumentToolsTests.cs, Woord.Tests/ChartTests.cs.
DevExpress source: C:\Program Files\DevExpress 26.2\Components\Sources\Win (DevExpress.XtraRichEdit, DevExpress.Spreadsheet,
DevExpress.Office). API documentation: the xml files in C:\Users\marti\.nuget\packages\devexpress.richedit.core\26.2.3 and
devexpress.spreadsheet.core\26.2.3.

First round: no earlier findings, no assumption register. The section Measured in the plan was measured in a scratch project; do not
re-raise it unless the source shows a case in which it does not hold, and then name that case.

Decided by the owner, do not report: a real Word chart made through the chat; numbers from the document pass through the model; rows of
the CSV or database do not go to the provider, column names and counts do; no refresh; the same chart in every letter; seven types; no
window to edit data. That the model could learn whether a name exists by asking to leave it out is accepted.

Scope: what will not work as written against this code; a wrong number in a chart without a message; a value, group name or label of the
CSV or database that reaches the provider; loss of the document or of a change. Not wanted: style, naming, praise, more abstraction,
features. An empty findings list is the right answer when the plan is sound; do not pad.

Answer these:

1. Findings of earlier rounds: none, skip.
2. Which ways are left for a value of the records to reach the provider: tool results, exceptions, the title or alternative text, the
   reading tools afterwards, the chat history, the merged data that is showing?
3. The number rules of FromRecords: which input gives a wrong number without a refusal, seen from what MergeSource really puts in the
   table (text for CSV, objects for databases)?
4. Changing through a copy in a RichEditDocumentServer: what is lost or changed that Undo, tracked changes, comments, bookmarks or a
   chart made in Word would show? Does replacing it in a table cell, or next to a field, go wrong?
5. LeaveOut by removing a whole row or column of the sheet: which chart made in Word gets wrong data without being refused?
6. Sharing the search for the paragraph with InsertText: which existing behaviour of insert_text could change?
7. Last: every ASSUMPTION the plan depends on; name the test that proves it, or say none exists.

Per finding: BLOCKING (a leak, data loss, a silently wrong number, or a wrong claim the plan rests on), SHOULD-FIX or ACCEPTED-RISK; the
file and line; the concrete input that goes wrong; a fix; VERIFIED or ASSUMPTION. Write findings as soon as you have them; be
economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
