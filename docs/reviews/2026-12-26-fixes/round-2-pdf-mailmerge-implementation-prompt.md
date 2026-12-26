REVIEW ONLY. No file changes, no state-changing git, no processes, no builds, no tests. Never open
appsettings.Development.json or appsettings.Local.json. Do not open anything under %APPDATA%.

Woord is a DevExpress 26.2.3 WinForms word processor on .NET 10 for one user on one desktop. You are reviewing the code
as it is now on branch feature/ai-mailmerge-pdf (commit 5aa5dc9). An earlier reviewer found problems in the first
version of each part; the author fixed them, and NOBODY has reviewed those fixes. Each card is one commit, so the fixes
cannot be seen apart from the first version: read the files whole.

Read, in this order:
1. docs/design.md: D5, D6, D7 and D9.
2. The earlier findings and what was decided: docs/reviews/2026-12-26-pdf-001/round-1-diff-decisions.md and
   docs/reviews/2026-12-26-mail-001/round-1-diff-decisions.md.
3. The code: Woord/Pdf/*.cs, Woord/MailMerge/*.cs, Woord/Form1.MailMerge.cs, Woord/Form1.cs, Woord/AppSettings.cs.
4. The tests: Woord.Tests/PdfConverterTests.cs, PdfLayoutTests.cs, RawPdf.cs, MailMergeTests.cs.
Leave out Woord/Ai and Woord/Sheets: another review covers those.

Accepted for now, do not report unless this code makes it worse (then say how):
- Connection strings as plain text in a local settings file (owner's standing rule). The query runs as typed, because the
  user owns the connection; it runs in a transaction that is always rolled back.
- Card MAIL-002: NUMPAGES counts the whole merged file; browsing records fills the undo list; blank lines inside quotes
  in a CSV.
- PDF import does not convert drawings and lines outside tables or coloured backgrounds, and gives all pages the size of
  page 1 (design D7).

Scope: correctness of the current code, above all of the fixes. What matters: data loss, a leak of document text, keys or
connection strings, wrong output without a message, crashes, hangs. Not wanted: style, naming, praise, more abstraction
layers, contrived cases a single desktop user will not meet, features deferred to later cards. An empty findings list is
the right answer when the code is sound; do not pad.

There is no assumption register for this repository. The NuGet cache is at C:/Users/marti/.nuget/packages (xml docs are
next to the assemblies) if you want to check an API. Label a claim about DevExpress or another library that you did not
check as ASSUMPTION.

Questions, answer each:
1. For each finding in the two decisions files: FIXED / NOT FIXED / OBSOLETE, with evidence (file:line, or the test that
   proves it). Is that test real and does it exercise that path?
2. PdfLayout.cs: which ordinary documents (letter, invoice, two-column article, report with a contents page, form, list)
   lose text, repeat text or get it in the wrong order, without a message? Give the geometry that does it.
3. ScanPictures.cs and the OCR path: which scans lose text or pictures? Check the coordinates (rotation, crop box, page
   origin, scale) and that images and streams are disposed.
4. PdfToDocumentConverter.cs: encrypted, damaged, empty and very large PDFs; Cancel at each stage; does a failure leave
   the open document untouched?
5. MergeSource.cs: delimiter and encoding detection, quotes, headers that are double or empty, numbers with leading zeros,
   dates, NULLs. Is there a database statement or provider for which the rollback does not hold and data changes after
   all?
6. MergeOutput.cs and FilePerRecordForm.cs: name collisions, names Windows refuses, existing files, a target that is open
   in another program, Cancel halfway, a source document that is still being edited. Where is a file of the user
   overwritten or lost, or does a letter get data of another record?
7. Form1.cs and Form1.MailMerge.cs: opening, saving and closing with unsaved changes, with a converted PDF, and with merge
   data on screen. Can a save write the values of a record in place of the fields, or overwrite the source PDF?
8. Last: every ASSUMPTION the code depends on: name the test that proves it, or say none exists.

For every finding give: an id, a severity (BLOCKING: a leak, data loss, a crash in normal use, or silently wrong output;
SHOULD-FIX; ACCEPTED-RISK), file and line, the concrete input or steps that go wrong and what happens then, a fix, and
VERIFIED (you followed the code path) or ASSUMPTION.

Write findings as soon as you have them; be economical with tool calls.

The last line must be exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
