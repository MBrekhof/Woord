REVIEW ONLY. Do not change files, do not run git commands that change state, do not start processes or builds. Never open
appsettings.Development.json or appsettings.Local.json.

## What is reviewed

Card CHART-001 in C:\Projects\woord: opening and saving a Word document removed its charts. The change is not committed yet; the
diff against 6286fdd is docs/reviews/2026-12-27-chart-001/diff.txt. Key files: Woord/Form1.cs, Woord.Tests/ChartTests.cs,
Woord.Tests/McpTests.cs (class Program), Woord/MailMerge/MergeOutput.cs, Woord/Pdf/PdfToDocumentConverter.cs, Woord/Program.cs,
Woord/Macros/RecoveryCopy.cs, Woord/Form1.Macros.cs.

## Design

DevExpress 26.2.3 drops charts while loading a document unless OfficeCharts.Instance.ActivateWinFormsCharts() ran before the editor
was created (https://docs.devexpress.com/WindowsForms/403054). Form1 is the only place in Woord that creates a RichEditControl.
Every RichEditDocumentServer (mail merge output, PDF conversion) is created in the process of a Form1, after it. SheetForm uses a
SpreadsheetControl, which has charts of its own. So the call sits at the top of the constructor of Form1.

Test Opening_and_saving_keeps_a_chart starts a process that opens and saves a file with the real Form1; it failed before the fix.
Test Every_merged_letter_gets_the_chart merges on a worker thread, to docx and to PDF; it already passed, because the test class
switches the charts on.

## Earlier rounds

None.

## Accepted for now, do not report (unless this change makes one worse; then say how)

- DevExpress does not keep charts in .odt files (documented limit).
- The rich text editor has no screens to insert or change a chart (CHART-002 lets the chat do that).

## Scope

Correctness and data loss in this diff, and other ways in which Woord still loses a chart of a document. Not wanted: style, naming,
praise, features deferred to later cards. An empty findings list is the right answer when the change is sound; do not pad.

## Questions

1. For each finding of earlier rounds: FIXED / NOT FIXED / OBSOLETE. (There are none.)
2. Is there a path in Woord that creates a RichEditControl or RichEditDocumentServer before, or without, the constructor of Form1?
3. Is there a path (merge, record preview, recovery copy, macro run, going back to the old text) where a chart is still lost, or where
   the charts now cause an error, for example on a worker thread?
4. Are the two tests real: would each fail when the behaviour it names breaks?
5. Every ASSUMPTION the design depends on: name the test that proves it, or say none exists.

## Format of a finding

Severity (BLOCKING: a leak, data loss, or a wrong claim the design rests on; SHOULD-FIX; ACCEPTED-RISK), file and line, the concrete
input that goes wrong, a fix, and VERIFIED or ASSUMPTION.

Write findings as soon as you have them; be economical with tool calls.

The last line is exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
