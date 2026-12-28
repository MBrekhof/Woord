REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or
appsettings.Local.json, and never open anything in %APPDATA%\Woord (settings.json holds real API keys, Recovery may hold documents).

Woord is a DevExpress 26.2.3 WinForms word processor on .NET 10, single user. Repo: C:\Projects\Woord, uncommitted. Your findings on the change
AI-005 (edits of the chat as tracked changes) are in docs/reviews/2026-12-28-ai-005/round-2-implementation-out.md. They were settled in
Woord/Ai/DocumentTools.cs, with tests in Woord.Tests/TrackedEditsTests.cs. All 463 tests pass. This round is only about those fixes.

What was done:
- Findings 1 and 3: Change notes the style and list of every paragraph that is there when all insertions are rejected (Old), and puts back what the edit
  overwrote (PutBack). The restriction to paragraphs of the same list in DeleteMark could go because of that.
- Finding 2: IsFree: a heading or list item of which the text was removed is not used again. A blank heading or list item still is: on Reject an empty
  line then has another format, and that is accepted.
- Finding 4: ReplaceText takes numbers instead of live ranges.
- Finding 5: Replace looks at the paragraph in which the removed text ends; text at the cursor goes through Replace too.
- Finding 6: Find switches the display mode within BeginUpdate and EndUpdate. Losing the horizontal scroll position is accepted.
- Known and accepted: after two occurrences directly next to each other an empty line stays, and with tracking on the rest of a heading stays a heading.

Answer these, with DevExpress source where needed (C:\Program Files\DevExpress 26.2\Components\Sources\Win\DevExpress.XtraRichEdit):

1. Old and PutBack: can the two lists have the same length but not match, so that a paragraph gets the format of another one? Can PutBack take away
   the format of new text? Think of insertions of the chat that a later edit removes for real, of tables, and of text that the user inserted with tracking on.
2. Replace with blocks: a position that is no longer right after Delete, for example when the removed range held a field, link, table or picture.
3. Without tracking: is any edit different from before, other than two occurrences next to each other?

Scope: only what damages a document or leaves the editor in another state. No style, naming, tests, praise or wishes. An empty list of findings is
the right answer when the fixes are sound. Per finding: BLOCKING, SHOULD-FIX or ACCEPTED-RISK; file and line; the concrete input that goes wrong; a
fix; VERIFIED or ASSUMPTION. Be economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
