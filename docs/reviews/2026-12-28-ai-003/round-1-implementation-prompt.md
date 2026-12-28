REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or appsettings.Local.json, and never open
anything in %APPDATA%\Woord (settings.json holds real API keys, Recovery may hold documents).

You review a small change in Woord, a DevExpress 26.2.3 WinForms word processor on .NET 10. Repo: C:\Projects\Woord, uncommitted. Only: git diff -- Woord/Ai/Markdown.cs, and
the test A_merge_field_has_the_format_it_was_written_in in Woord.Tests/DocumentToolsTests.cs. Other uncommitted changes belong to other cards.

What it does: the chat writes {{Name}} in Markdown, and AddMergeFields makes a merge field of it. It deleted the text and created the field there, so a field in **bold** came out normal. Now
the text is replaced in place by the code of the field, and that range becomes the field. The tests for merge fields, tracked edits and photos pass.

Answer these, with DevExpress source where needed (C:\Program Files\DevExpress 26.2\Components\Sources\Win\DevExpress.XtraRichEdit):

1. Is the range (start, code.Length) always exactly the code: at the start or end of a document or a table cell, next to another field, two fields without a space between them, a name with quotes,
   spaces or letters outside ASCII?
2. Does the range that AddMergeFields returns still cover everything that was inserted? The callers use it.
3. With tracked changes on, does Replace do something else than Delete followed by Fields.Create did? See how DocumentTools tracks the edits of the chat.
4. Is one undo still one step?

Per finding: BLOCKING, SHOULD-FIX or ACCEPTED-RISK; the file and line; the concrete input that goes wrong; a fix; VERIFIED or ASSUMPTION. An empty findings list is the right answer when the
change is sound; do not pad. Be economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
