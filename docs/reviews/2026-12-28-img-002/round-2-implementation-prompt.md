REVIEW ONLY. No file changes, no state-changing git, no processes or builds, no requests to Openverse. Never open appsettings.Development.json or
appsettings.Local.json, and never open anything in %APPDATA%\Woord (settings.json holds real API keys, Recovery may hold documents).

You review a change in Woord, a DevExpress 26.2.3 WinForms word processor on .NET 10, Windows only, single user. Repo: C:\Projects\Woord, branch
master, uncommitted. The change is docs/reviews/2026-12-28-img-002/round-2.diff. New files: Woord/Photos/Openverse.cs, Woord/Photos/PhotoForm.cs,
Woord/Ai/DocumentTools.Photos.cs, Woord/Form1.Photos.cs, Woord.Tests/PhotoTests.cs.

What it does: Web Photo on the Insert page searches Openverse, the user picks a photo, and it goes into the document with a credit line. How it works is D18 in
docs/design.md; your findings on the plan and what was done with each are in round-1-plan-out.md and round-1-plan-decisions.md in the same folder. Known and
accepted: 10 searches a day without a key, no preview for many photos of Wikimedia, a cell that becomes wider, no isolating characters around right-to-left text.

DevExpress source: C:\Program Files\DevExpress 26.2\Components\Sources\Win\DevExpress.XtraRichEdit and DevExpress.XtraBars.

Scope: something that goes out without the user knowing; a wrong or missing credit; a photo that arrives damaged, turned or in wrong colours; a document that is damaged,
also after Undo, Accept or Reject; a window that hangs, leaks or shows the wrong photo; a regression for charts, tables and pictures of the chat through OwnParagraph. Not
wanted: style, naming, praise, wishes, contrived input. An empty findings list is the right answer when the change is sound; do not pad.

Answer these:

1. Per finding 1 to 10 of round 1: FIXED, NOT-FIXED or REGRESSED, with the line that shows it. One line each. For finding 2 the measurement counts.
2. Openverse.Get: disposing of the response and the stream, cancel while reading, the timeout of HttpClient once the headers are there, a server that stops halfway.
3. Prepare and Draw: which ordinary photo from Flickr or Wikimedia ends up wrong? Look at grey JPEGs, colour profiles, and what useEmbeddedColorManagement does here.
4. AddLink: can it pick another link than the new one? What do the links do to positions that are used after it?
5. PhotoForm: the async handlers together with Stop, closing, a double click on a photo and Enter in the box; items and bitmaps after Clear.
6. OwnParagraph: the new branch for an empty heading or list item with tracking on, for a chart, a table and a picture of the chat. Is the place still right?
7. Last: every ASSUMPTION the change depends on; name the test that proves it, or say none exists.

Per finding: BLOCKING, SHOULD-FIX or ACCEPTED-RISK; the file and line; the concrete input that goes wrong; a fix; VERIFIED or ASSUMPTION.
Be economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
