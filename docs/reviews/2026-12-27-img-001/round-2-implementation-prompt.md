REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or
appsettings.Local.json, and never open %APPDATA%\Woord\settings.json (it holds a real API key).

You review the implementation of AI images through the chat in Woord, a DevExpress 26.2.3 WinForms word processor on .NET 10 for a
single user. Repo: C:\Projects\woord, branch master, uncommitted. The change is docs/reviews/2026-12-27-img-001/round-2.diff; the files are
Woord/Ai/ImageMaker.cs, Woord/Ai/ImageForm.cs, Woord/Ai/ImageSettingsForm.cs, Woord/Ai/DocumentTools.Images.cs, Woord/Ai/DocumentTools.cs,
Woord/Ai/DocumentTools.Charts.cs, Woord/Ai/AiClient.cs, Woord/Ai/AiProfile.cs, Woord/AppSettings.cs, Woord/Form1.Ai.cs,
Woord.Tests/ImageMakerTests.cs, Woord.Tests/ImageToolsTests.cs, Woord.Tests/FakeModel.cs, Woord.Tests/DocumentToolsTests.cs.

Plan: docs/plans/2026-12-27-images.md; its section Changes after review round 1 overrides the rest. Design:
docs/plans/2026-12-27-images-design.md.
DevExpress source: C:\Program Files\DevExpress 26.2\Components\Sources\Win. API documentation of LLMTornado: the xml file in
C:\Users\marti\.nuget\packages\llmtornado\3.8.87\lib\net10.0.

Earlier round: round-1-plan-out.md and round-1-plan-decisions.md in docs/reviews/2026-12-27-img-001.

No assumption register in this repo; the section Measured in the plan is measured, do not re-raise it without a case from the source.
Also measured since: LLMTornado itself blanks out the key in the body of an answer, but not in the headers of the request that it puts in the
message; Google gets its key in the address (?key=), and that address is not in the message.

Accepted for now, do not report (unless this change makes one worse; then say how): the merged record that is showing reaches the chat
model (card AI-004); a picture may be wider than its table cell, as with charts; names of models in the list go out of date, the user can
type another; no real provider has been tried yet, because there is no key.

Decided by the owner, do not report: a tool of the chat with a window; nothing is sent before the user has read the description and
pressed Make; Again makes a new picture and does not retouch; the document is blocked while the window is open; a separate image model
with its own key, stored as plain text in the settings like the other keys; Google, OpenAI and xAI.

Scope: something that reaches the image provider without the user having been able to see it; the API key reaching the chat model, the
document or the screen; loss of the document or of a change; a picture or description that is not the one shown; behaviour of the charts
and of error messages of the chat that changed. Not wanted: style, naming, praise, features deferred to later cards. An empty findings
list is the right answer when the change is sound; do not pad.

Answer these:

1. For each finding of the earlier round: FIXED / NOT FIXED / OBSOLETE, with evidence (file:line or the test that proves it). Is that test
   real and does it exercise that path?
2. AiClient.Readable: which messages does the chat now lose or garble, compared with before (the pattern that cuts off the request part, the
   type of the exception that callers or DevExpress look at, a missing inner exception)?
3. ImageForm: go through Make, edit, Again, Stop, an error, a late answer, Insert, closing during a request, and the cancellation from
   outside. Which order leaves a wrong button, a wrong picture, an exception in an async void handler, or a disposed object in use?
4. DocumentTools.Images.cs: what is left in the document or in Undo when an exception comes at any point after the window? Is the size
   right for landscape pages, for sections with another size, and for an empty document?
5. Charts: does the shared code (Place, OwnParagraph, TextWidth) behave exactly as before for charts?
6. ImageSettingsForm and Form1: can a key go to another provider, or a setting of another window be lost?
7. Last: every ASSUMPTION the change depends on; name the test that proves it, or say none exists.

Per finding: BLOCKING (a leak, data loss, or a wrong claim the design rests on), SHOULD-FIX or ACCEPTED-RISK; the file and line; the
concrete input that goes wrong; a fix; VERIFIED or ASSUMPTION. Write findings as soon as you have them; be economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
