REVIEW ONLY. No file changes, no state-changing git, no processes, no builds, no tests. Never open
appsettings.Development.json or appsettings.Local.json. Do not open anything under %APPDATA%.

Woord is a DevExpress 26.2.3 WinForms word processor on .NET 10 for one user on one desktop. You are reviewing the code
as it is now on branch feature/ai-mailmerge-pdf (commit 5aa5dc9). An earlier reviewer found problems in the first
version of each part; the author fixed them, and NOBODY has reviewed those fixes. Each card is one commit, so the fixes
cannot be seen apart from the first version: read the files whole.

Read, in this order:
1. docs/design.md: D1 to D4, D8 and D9.
2. The earlier findings and what was decided: docs/reviews/2026-12-26-ai-001/round-1-diff-decisions.md,
   docs/reviews/2026-12-26-mcp-001/round-1-diff-decisions.md, docs/reviews/2026-12-26-xls-001/round-1-diff-decisions.md.
3. The code: Woord/Ai/*.cs (McpConnections.cs is the largest unreviewed fix), Woord/Form1.Ai.cs, Woord/Form1.cs,
   Woord/AppSettings.cs, Woord/Program.cs, Woord/Sheets/SheetForm.cs.
4. The tests: Woord.Tests/AiClientTests.cs, DocumentToolsTests.cs, FakeModel.cs, McpTests.cs, SheetFormTests.cs.
Leave out Woord/Pdf and Woord/MailMerge: another review covers those.

Accepted for now, do not report unless this code makes it worse (then say how):
- API keys, MCP headers and connection strings as plain text in a local settings file (owner's standing rule).
- AI edits without approval, because Undo takes them back. MCP client only, no hosted server.
- The LLMTornado adapter drops Claude's thinking blocks between tool calls (design D1).
- Card AI-002: footnote text is read inside the paragraph; a tool call with empty arguments shows a parser error; two
  tool results go to Google as two messages.
- Card XLS-002: a save that fails halfway may lose the file.
- No real AI provider, npm/uvx/docker MCP server or macro workbook has been tried yet.

Scope: correctness of the current code, above all of the fixes. What matters: data loss, a leak of document text, keys or
connection strings, wrong output without a message, crashes, hangs, processes left behind. Not wanted: style, naming,
praise, more abstraction layers, contrived cases a single desktop user will not meet, features deferred to later cards.
An empty findings list is the right answer when the code is sound; do not pad.

There is no assumption register for this repository. The NuGet cache is at C:/Users/marti/.nuget/packages (xml docs are
next to the assemblies) if you want to check an API. Label a claim about DevExpress or another library that you did not
check as ASSUMPTION.

Questions, answer each:
1. For each finding in the three decisions files: FIXED / NOT FIXED / OBSOLETE, with evidence (file:line, or the test that
   proves it). Is that test real and does it exercise that path?
2. McpConnections.cs: go through the life of a connection. Start, slow start, failure while starting, a server that
   ignores a closed stdin, a call in progress, a cancelled call, settings changed while connected, Woord closing at each
   of those moments, two questions in quick succession. Where does a process stay behind, a task hang, an exception get
   lost, a lock deadlock with the UI thread, or an object get used after it was disposed?
3. How the command goes to cmd.exe, the working folder and the environment: is there still input that does something else
   than what the user typed in the settings screen?
4. ApprovalForm and ChatPanel: can a tool, a server or document text still hide or fake what is sent, or get a call
   through without the user's click? Is 'until Woord closes' tied tightly enough to one tool of one server?
5. DocumentTools and Markdown: which input makes an edit land in the wrong place, lose text or formatting outside the
   edited part, or fetch something from the network?
6. SheetForm and Program: every way to save, save as, open and close, also with a file that is locked, read-only,
   protected with a password or damaged. Where are changes lost or is a wrong file overwritten?
7. AppSettings: two windows or processes writing at the same time, a damaged file, a full disk.
8. Last: every ASSUMPTION the code depends on: name the test that proves it, or say none exists.

For every finding give: an id, a severity (BLOCKING: a leak, data loss, a crash in normal use, or silently wrong output;
SHOULD-FIX; ACCEPTED-RISK), file and line, the concrete input or steps that go wrong and what happens then, a fix, and
VERIFIED (you followed the code path) or ASSUMPTION.

Write findings as soon as you have them; be economical with tool calls.

The last line must be exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
