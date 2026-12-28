REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or
appsettings.Local.json, and never open anything in %APPDATA%\Woord (settings.json holds real API keys, Recovery may hold documents).

You review a small plan for Woord, a DevExpress 26.2.3 WinForms word processor on .NET 10, Windows only, single user. Repo: C:\Projects\Woord. The
plan is docs/plans/2026-12-28-tracked-ai-edits.md. The code it changes: Woord/Ai/DocumentTools.cs (Change, Replace), Woord/Ai/DocumentTools.Charts.cs
(Edit, Insert), Woord/Ai/DocumentTools.Images.cs, Woord/Ai/Markdown.cs, Woord/Form1.Ai.cs, Woord/AppSettings.cs. Other uncommitted changes in the
tree belong to another card (the Data page) and are not part of this review.

Decided by the user: there is a switch, and without it nothing changes. The measurements in the plan were made by running the real tools.

DevExpress source: C:\Program Files\DevExpress 26.2\Components\Sources\Win\DevExpress.XtraRichEdit.

Scope: an edit that is not tracked or tracked under the wrong author; Accept or Reject that damages the document; tracking or author left on after an
edit; a position in our code that is wrong because deleted text stays in the document while tracking. Not wanted: style, wishes, extra features. An
empty findings list is the right answer when the plan is sound; do not pad.

Answer these:

1. Every place in DocumentTools and Markdown that calculates a position from a length after Delete or InsertText: is it still right when Delete leaves the
   text where it is? Give the concrete call that goes wrong, if any.
2. TrackChanges.Enabled and Options.Annotations.Author set and restored inside or around BeginUpdate and EndUpdate: when does the editor read them, does
   either end up in Undo, in Modified, in the saved document or in the recovery copy (Woord/Autosave.cs, Form1.TakeSnapshot)?
3. A deletion of text that the chat itself, the user, or another author inserted as a tracked change.
4. Deleting the paragraph mark as well: before a table, in a cell, in a list, at the end of the document.
5. Last: every ASSUMPTION the plan depends on; name the planned test that proves it, or say none exists.

Per finding: BLOCKING, SHOULD-FIX or ACCEPTED-RISK; the file and line; the concrete input that goes wrong; a fix; VERIFIED or ASSUMPTION.
Be economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
