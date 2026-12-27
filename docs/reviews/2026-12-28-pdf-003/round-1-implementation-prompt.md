REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or
appsettings.Local.json, and never open anything in %APPDATA%\Woord (settings.json holds real API keys, Recovery may hold documents).

You review a small change in Woord, a DevExpress 26.2.3 WinForms word processor on .NET 10, Windows only, single user. Repo: C:\Projects\Woord,
branch master, uncommitted. The change is docs/reviews/2026-12-28-pdf-003/round-1.diff; the files are Woord/Form1.cs, docs/design.md,
Woord.Tests/SafeFileTests.cs and Woord.Tests/AutosaveTests.cs.

What it does: Save As with type PDF in the Word window makes a copy. The window goes on with the document, and Modified, the name and the format stay.
Before, the PDF became the current file and the document counted as saved. The Excel window already works this way: Woord/Sheets/SheetForm.cs, Save.
Decided by the user; do not discuss whether it is wanted. Plain text, RTF and HTML stay as they are, also decided.

DevExpress source: C:\Program Files\DevExpress 26.2\Components\Sources\Win\DevExpress.XtraRichEdit.

No assumption register in this repo and no earlier round.

Scope: a way in which the user loses work, is told the wrong thing, or cannot save any more; every caller of Save, SaveOrTell and SaveTo (Ctrl+S,
Save As, closing the window, a new document without a name, a document opened from a template, a recovered document, a macro); a difference
between ExportToPdf(stream) and what the Save As path wrote before that the user would notice. Not wanted: style, naming, praise. An empty
findings list is the right answer when the change is sound; do not pad.

Answer these:

1. Every caller: what happens now when the user picks PDF?
2. ExportToPdf(stream) against SaveDocumentToStream with the PDF format: options, title, revision, events, Modified.
3. Do the tests exercise the real path?
4. Last: every ASSUMPTION the change depends on; name the test that proves it, or say none exists.

Per finding: BLOCKING, SHOULD-FIX or ACCEPTED-RISK; the file and line; the concrete input that goes wrong; a fix; VERIFIED or ASSUMPTION.
Be economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
