REVIEW ONLY. No file changes, no state-changing git, no processes or builds, no requests to Openverse. Never open appsettings.Development.json or
appsettings.Local.json, and never open anything in %APPDATA%\Woord (settings.json holds real API keys, Recovery may hold documents).

You review a plan, before any code, for Woord: a DevExpress 26.2.3 WinForms word processor on .NET 10, Windows only, single user. Repo: C:\Projects\Woord,
branch master. The plan is docs/plans/2026-12-28-web-photos.md. The working tree also has the uncommitted card XLS-003 (Woord/MailMerge); leave that out.

Decided by the user: a search window with thumbnails, Openverse as the source, the user picks, the photo is embedded with a credit line, and the chat never
loads a picture from the web. Under Choices of Claude are choices that the user can still turn around; report one only when it breaks something.

Read: Woord/Ai/DocumentTools.Images.cs, Woord/Ai/DocumentTools.cs (Change, OwnParagraph, Place, TextSize), Woord/Ai/ImageForm.cs, Woord/Ai/ImageMaker.cs,
Woord/Form1.Data.cs, D3, D12 and D16 in docs/design.md. DevExpress source: C:\Program Files\DevExpress 26.2\Components\Sources\Win\DevExpress.XtraRichEdit
and DevExpress.XtraBars (GalleryControl).

Scope: something the user sends or loads without knowing; a wrong or missing credit; a document that is damaged or gets very large; a window that hangs or shows
the wrong photo; a claim in the plan that is wrong. Not wanted: style, naming, praise, wishes, contrived input. An empty findings list is the right answer when the
plan is sound; do not pad.

Answer these:

1. The download: https after a redirect with HttpClient, the size limit without a Content-Length, a picture with few bytes and very many pixels, EXIF
   orientation, CMYK, an animated or 16-bit PNG in GDI+.
2. The credit: do title, creator, licence and links in this form satisfy CC BY and BY-SA 2.0 to 4.0, also for a photo that Woord made smaller? What about a title or
   creator with markup, line ends or right-to-left text?
3. Inserting two paragraphs, one with links, in one Change: after a list item, in a table cell, at the end of the document, with tracking of the user on. Which
   call for the link changes a style, or the theme of the document?
4. The window: which control fits (GalleryControl or another), and how does it show 20 to 240 thumbnails that arrive one by one on the UI thread? Order,
   disposing of the images, closing halfway.
5. The limits: does More count as a search? What does the user see on the eleventh search?
6. Last: every ASSUMPTION the plan depends on; name the test that proves it, or say none exists.

Per finding: BLOCKING, SHOULD-FIX or ACCEPTED-RISK; the file and line; the concrete input that goes wrong; a fix; VERIFIED or ASSUMPTION.
Be economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
