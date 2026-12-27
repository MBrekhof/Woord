REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or
appsettings.Local.json, and never open %APPDATA%\Woord\settings.json (it holds a real API key).

You review the plan for AI images through the chat in Woord, a DevExpress 26.2.3 WinForms word processor on .NET 10 for a single user.
Repo: C:\Projects\woord, branch master (nothing of this plan is implemented yet).

Read: docs/plans/2026-12-27-images.md (the plan) and docs/plans/2026-12-27-images-design.md (the design), then Woord/Ai/DocumentTools.cs,
Woord/Ai/DocumentTools.Charts.cs, Woord/Ai/ChatPanel.cs, Woord/Ai/AiClient.cs, Woord/Ai/AiProfile.cs, Woord/Ai/AiSettingsForm.cs,
Woord/Ai/ApprovalForm.cs, Woord/AppSettings.cs, Woord/Form1.Ai.cs, Woord.Tests/DocumentToolsTests.cs, Woord.Tests/FakeModel.cs.
DevExpress source: C:\Program Files\DevExpress 26.2\Components\Sources\Win (DevExpress.XtraRichEdit). API documentation of LLMTornado: the
xml file in C:\Users\marti\.nuget\packages\llmtornado\3.8.87\lib\net10.0.

First round: no earlier findings, no assumption register. The section Measured in the plan was measured in a scratch project; do not
re-raise it unless the source shows a case in which it does not hold, and then name that case.

Decided by the owner, do not report: a tool of the chat with a window; nothing is sent before the user has read the description and
pressed Make; Again makes a new picture and does not retouch; the document is blocked while the window is open; a separate image model
with its own key, stored as plain text in the settings like the other keys; Google, OpenAI and xAI.

Accepted for now, do not report (unless this change makes one worse; then say how): the merged record that is showing reaches the chat
model (card AI-004); a picture may be wider than its table cell, as with charts; names of models in the list go out of date, the user can
type another.

Scope: what will not work as written against this code; something that reaches the image provider without the user having seen it; the
API key reaching the chat model, the document or the screen; loss of the document or of a change; a picture that is not the one shown;
behaviour of the charts that changes through the shared code. Not wanted: style, naming, praise, more abstraction, features. An empty
findings list is the right answer when the plan is sound; do not pad.

Answer these:

1. Findings of earlier rounds: none, skip.
2. The window opens from a tool call: the function runs on the UI thread inside Control.InvokeAsync (class OnUiThread) and shows a modal
   dialog there, with an async request running inside the dialog. What goes wrong with the message loop, the synchronization context, Stop
   of the chat, closing the main window, or the lease of InvokeAsync? Compare with ApprovalForm, which is shown from Form1.
3. Between finding the place and inserting, the modal window has been open. What can have changed in the document in that time?
4. Which ways are left for the API key to come out: exceptions of LLMTornado, inner exceptions, the FunctionInvokingChatClient with
   IncludeDetailedErrors, the settings window?
5. Is what the user sees in the box always exactly what is sent, and is the picture on show always the one that is inserted with the
   description it was made from? Look at the order of Make, edit, Again, Stop, a late answer and Insert.
6. Sharing the code of Insert in DocumentTools.Charts.cs: which behaviour of the charts could change?
7. Last: every ASSUMPTION the plan depends on; name the test that proves it, or say none exists.

Per finding: BLOCKING (a leak, data loss, or a wrong claim the plan rests on), SHOULD-FIX or ACCEPTED-RISK; the file and line; the
concrete input that goes wrong; a fix; VERIFIED or ASSUMPTION. Write findings as soon as you have them; be economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
