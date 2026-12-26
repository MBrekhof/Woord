REVIEW ONLY. No file changes, no state-changing git, no processes, no builds, no tests. Never open
appsettings.Development.json or appsettings.Local.json. Do not open anything under %APPDATA%.

Woord is a DevExpress 26.2.3 WinForms word processor on .NET 10 for one user on one desktop. You are reviewing ONE commit,
c18c39f on branch feature/ai-mailmerge-pdf: the fixes made after the previous review round. NOBODY has reviewed them. The
working tree has the same code. The full diff against its parent is in docs/reviews/2026-12-26-fixes/round-3.diff.

Read, in this order:
1. The diff: docs/reviews/2026-12-26-fixes/round-3.diff.
2. docs/design.md.
3. The previous round, findings and decisions, all in docs/reviews/2026-12-26-fixes:
   round-2-ai-mcp-excel-implementation-out.md, round-2-ai-mcp-excel-implementation-decisions.md,
   round-2-pdf-mailmerge-implementation-out.md, round-2-pdf-mailmerge-implementation-decisions.md.
   Earlier rounds are in docs/reviews/2026-12-26-*; open them only when you need the background of a line.
4. The changed files whole, where the diff alone does not show enough.

Accepted for now, do not report unless this commit makes it worse (then say how):
- API keys and connection strings as plain text in a local settings file (owner's standing rule).
- Everything marked REJECTED or ACCEPTED-RISK in the two decisions files, unless the evidence given there is wrong: then
  give the input that shows it.
- Card PDF-002: a signature written through typed text is lost on a scan. Card AI-003: a merge field the chat writes in
  bold comes out normal. Cards MAIL-002, AI-002 and XLS-002, described in the earlier decisions files.
- PDF import does not convert drawings and lines outside tables or coloured backgrounds, and gives all pages the size of
  page 1 (design D7).

Scope: correctness of this commit, above all what it BREAKS that worked before. What matters: data loss, a leak of document
text, keys or connection strings, wrong output without a message, crashes, hangs, deadlocks, processes left running. Not
wanted: style, naming, praise, more abstraction layers, contrived cases a single desktop user will not meet, features
deferred to later cards. An empty findings list is the right answer when the change is sound; do not pad.

There is no assumption register for this repository. The NuGet cache is at C:/Users/marti/.nuget/packages and the DevExpress
sources are at C:/Program Files/DevExpress 26.2/Components/Sources if you want to check an API. Label a claim about
DevExpress or another library that you did not check as ASSUMPTION.

Questions, answer each:
1. For each finding marked TAKEN in the two decisions files: FIXED / NOT FIXED / OBSOLETE, with evidence (file:line, or the
   test that proves it). Is that test real and does it exercise that path?
2. McpConnections.cs: go through connecting, a call, Test, Retry and closing the window, also at the same time. Is there an
   order that deadlocks (the semaphore, the UI thread that waits for DisposeAsync), leaves a server running, uses something
   that was disposed, or runs a tool without the approval it needs?
3. AppSettings.cs: can two windows, a locked file, a read-only file or a crash still lose keys or other settings? Is the
   named mutex always released, and by the thread that took it?
4. DocumentTools.cs: which replace or insert calls that worked before now give a wrong place, a wrong format or a wrong
   answer to the model?
5. PdfLayout.cs: which ordinary documents (letter, invoice, two-column article, report with a contents page, form, list,
   price table) come out WORSE than before this commit: lost text, repeated text, the wrong order, a table torn apart or a
   table made of ordinary text? Give the geometry.
6. PdfToDocumentConverter.cs and ScanPictures.cs: the same question for scans and pages with pictures. Check the coordinates
   in FormPlacement, the crop box and the text angle, and what happens when the internal members it reads are not there.
7. MergeSource.cs, MergeOutput.cs and the Form1 files: what did this commit break in opening, saving, closing, the window
   title or the merge?
8. Last: every ASSUMPTION this commit depends on: name the test that proves it, or say none exists.

For every finding give: an id, a severity (BLOCKING: a leak, data loss, a crash in normal use, or silently wrong output;
SHOULD-FIX; ACCEPTED-RISK), file and line, the concrete input or steps that go wrong and what happens then, a fix,
VERIFIED (you followed the code path) or ASSUMPTION, and whether it is NEW in this commit or was there before.

Write findings as soon as you have them; be economical with tool calls.

The last line must be exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
