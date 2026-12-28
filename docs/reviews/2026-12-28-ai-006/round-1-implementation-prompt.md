REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or appsettings.Local.json, and never open
anything in %APPDATA%\Woord (settings.json holds real API keys, Recovery may hold documents).

You review a small change in Woord, a DevExpress 26.2.3 WinForms word processor on .NET 10. Repo: C:\Projects\Woord, uncommitted. Only: git diff -- Woord/Ai/DocumentTools.cs, and the
test A_protected_document_is_only_read in Woord.Tests/DocumentToolsTests.cs. Other uncommitted changes belong to other cards.

What it does: the tools of the chat changed a document that is protected, because the document API of DevExpress does not look at the protection. Now OnUiThread, through which every
tool goes, refuses all tools except the four that only read. Known and meant that way: parts that this user may edit in a protected document are refused as well; macros and the mail merge are not part
of this.

Answer these, with DevExpress source where needed (C:\Program Files\DevExpress 26.2\Components\Sources\Win\DevExpress.XtraRichEdit):

1. Is Document.IsDocumentProtected true for every way to protect: a file from Word that is protected for reading only, for comments only, for tracked changes only or for forms, and without a password?
   Would a document be refused in which the user can type normally?
2. Is there a tool of the chat that changes the document and gets past this, or one that only reads and is refused?
3. Can the document become protected between this check and the change, while the window of ask_data or insert_image is open?

Per finding: BLOCKING, SHOULD-FIX or ACCEPTED-RISK; the file and line; the concrete input that goes wrong; a fix; VERIFIED or ASSUMPTION. An empty findings list is the right answer when the
change is sound; do not pad. Be economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
