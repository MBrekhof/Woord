REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or
appsettings.Local.json, and never open anything in %APPDATA%\Woord (settings.json holds real API keys, Recovery may hold documents).

You review a change in Woord, a DevExpress 26.2.3 WinForms word processor on .NET 10, Windows only, single user. Repo: C:\Projects\Woord, branch
master, uncommitted. The change is docs/reviews/2026-12-28-ai-005/round-2.diff. The files are Woord/Ai/DocumentTools.cs,
Woord/Ai/DocumentTools.Charts.cs, Woord/Ai/DocumentTools.Table.cs, Woord/Form1.Ai.cs, Woord/AppSettings.cs and Woord.Tests/TrackedEditsTests.cs.

What it does: a switch on the AI page that makes every edit of the chat a tracked change. How it was built is D16 in docs/design.md; your findings on
the plan and what was done with each are in round-1-plan-out.md and round-1-plan-decisions.md in the same folder. Decided by the user: there is a
switch, and without it an edit is one step in Undo, as before. The empty line that stays in the cases named in D16 is known and accepted.

DevExpress source: C:\Program Files\DevExpress 26.2\Components\Sources\Win\DevExpress.XtraRichEdit.

Scope: Accept or Reject that damages the document; an edit that is not tracked; tracking, author or display mode left changed after an edit or an error;
a regression for edits without tracking, or for a user who tracks changes without the switch. Not wanted: style, naming, praise, wishes. An empty
findings list is the right answer when the change is sound; do not pad.

Answer these:

1. Per finding F1 to F6 of round 1: FIXED, NOT-FIXED or REGRESSED, with the line that shows it. One line each.
2. Replace with blocks: go through the new order (delete, own paragraph in front, insert, Break, DeleteMark). A selection in a header or text box; text of
   two paragraphs replaced at once; only the start or the end of a paragraph replaced; all occurrences replaced at once, two of them in one paragraph.
3. TrackFormatting off in Change: which edit of the tools now changes formatting of text that was there already, so that Reject does not bring it back?
4. Find switching the display mode: what does the editor do with the selection, the scroll position, Undo and Modified?
5. Without tracking and without revisions: is any edit different from before this change?
6. Last: every ASSUMPTION the change depends on; name the test that proves it, or say none exists.

Per finding: BLOCKING, SHOULD-FIX or ACCEPTED-RISK; the file and line; the concrete input that goes wrong; a fix; VERIFIED or ASSUMPTION.
Be economical with tool calls.

Last line exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
