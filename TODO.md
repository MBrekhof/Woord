# TODO — Woord

DevExpress WinForms RichEdit word processor (`net10.0-windows`, DX 25.2).

## P1: High

#### AI-001: AI integration for the editor

DX 25.2 has **native** AI integration — LLMTornado is not needed for the core path
(fallback only if a provider can't be reached via `IChatClient`).

- Add `DevExpress.AIIntegration.WinForms` package. RichEditControl gets built-in AI
  Assistant extensions: Change Style/Tone, Expand, Explain, Proofread, Shorten,
  Summarize, Translate, Ask AI Assistant.
- Register any `Microsoft.Extensions.AI.IChatClient` in `Program.cs`:
  `AIExtensionsContainerDesktop.Default.RegisterChatClient(client)`. Supported:
  OpenAI, Azure OpenAI, Anthropic (Claude), Semantic Kernel, Ollama, ONNX local.
- **API keys via UI**: settings dialog (provider, endpoint/model, key). Store
  DPAPI-encrypted (`ProtectedData`, CurrentUser scope) under `%APPDATA%\Woord` —
  never plaintext config/env. Re-register the chat client when settings change.
- Optional chat panel: `AIChatControl` (`DevExpress.AIIntegration.WinForms.Chat`).
  Caveats: uses BlazorWebView, requires SDK change to `Microsoft.NET.Sdk.Razor` and a
  Universal/DXperience subscription. Decide whether we want it or a native-controls chat.
- Docs: docs.devexpress.com/WindowsForms/405151 (overview), /405153 (assistant),
  /405218 (chat control), /405336 (custom extensions, confirmed 25.2).

#### MCP-001: MCP support (asking questions etc.)

Primary reading: Woord as **MCP client** — the AI assistant/chat can call tools on
configured MCP servers to answer questions.

- Use the official `ModelContextProtocol` C# SDK. Connect to servers (stdio + HTTP),
  map their tools to `AIFunction`s and wire via `Microsoft.Extensions.AI`
  function invocation on the registered `IChatClient`.
- Server list managed in the same settings dialog as AI-001. Depends on AI-001.
- Alternate reading to confirm before building: Woord **hosting** an MCP server that
  exposes the open document (read text, answer questions, apply edits) to external
  agents like Claude Code. Cheap to add with the same SDK — clarify scope first.

#### XLS-001: Excel support

- DX native: `SpreadsheetControl` (XtraSpreadsheet) — open/edit/save `.xlsx` with its
  own ribbon pages. Decide the document model first: separate spreadsheet window vs
  tabbed documents hosting both editor types.
- Bonus: AI Assistant extensions from AI-001 also apply to Spreadsheet (Summarize,
  Explain, Proofread, Translate) plus Explain Formula.
