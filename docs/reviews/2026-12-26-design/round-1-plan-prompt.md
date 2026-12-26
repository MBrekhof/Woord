REVIEW ONLY. No file changes, no state-changing git, no processes or builds. Never open appsettings.Development.json or
appsettings.Local.json.

You are giving a second opinion on the design of Woord, a DevExpress 26.2.3 WinForms word processor on .NET 10 for a
single user (an experienced XAF/.NET developer). Read docs/design.md, then Woord/Form1.cs and Woord/Woord.csproj. The
NuGet cache is at C:/Users/marti/.nuget/packages if you want to check an API (xml docs are next to the assemblies).

This is the first round, there are no earlier findings and no assumption register.

Accepted, do not report: API keys as plain text in a local settings file (owner's standing rule); one large designer
file; LLMTornado as the AI base (owner's decision).

Scope: which design choices would you make differently, and what will not work as written. Not wanted: style, naming,
praise, more abstraction layers. An empty findings list is right if the design is sound. Do not pad.

Answer these, each with a clear choice and one or two sentences of reasoning:

1. D3: native chat panel or the DevExpress AIChatControl (BlazorWebView)? Consider markdown rendering, tool approval
   UI, streaming and maintenance.
2. D4: MCP client only, or also host an MCP server that exposes the open document? Is the approval model right?
   Consider prompt injection from document text (an opened document can contain instructions for the model).
3. D5: anything wrong with DataTable plus TextFieldParser plus typed SQL? How would you handle many records, NULLs,
   dates and numbers in the merge output, and file name collisions with one file per record?
4. D7: is geometry-based reconstruction the right first version? Which heuristics matter most for a usable result
   (multi-column pages, hyphenation, headers and footers, tables, ligatures, rotated text), and which can wait?
5. D8: separate Excel window or tabbed documents?
6. The build order.
7. One or two inexpensive ideas that use the combination of these features (AI, mail merge, PDF, Excel) and that a
   Word user would really use. No governance or role features.
8. Last: every ASSUMPTION the design depends on; name what would prove it.

For every problem give: a severity (BLOCKING, SHOULD-FIX or ACCEPTED-RISK), the design section, the concrete input or
situation that goes wrong, a fix, and VERIFIED or ASSUMPTION.

Write findings as soon as you have them; be economical with tool calls.

The last line must be exactly: BLOCKING: n, SHOULD-FIX: n, ACCEPTED-RISK: n
