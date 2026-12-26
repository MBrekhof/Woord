# Woord design (2026-12-26)

DevExpress WinForms word processor, `net10.0-windows`, DevExpress 26.2.3. One user, one desktop, no server.
Asked for: multi-provider AI on LLMTornado, MCP, mail merge (database or CSV), PDF out and PDF to editable document,
Excel.

## Verified facts (scratch project, 26.2.3)

- `LlmTornado.Microsoft.Extensions.AI` 1.1.74 has `TornadoChatClient : IChatClient` (constructor takes a `TornadoApi`
  and a model name). DevExpress AI commands accept any `IChatClient` through
  `AIExtensionsContainerDesktop.Default.RegisterChatClient`.
- LLMTornado providers include OpenAi, Anthropic, Google, Mistral, Groq, DeepSeek, XAi, OpenRouter, Cohere and Custom
  (own base URL: Ollama, LM Studio, vLLM).
- The RichEditControl has no PDF import. Loading a PDF can even succeed as garbage text (DevExpress ticket T1216265), so
  PDFs must be recognised by magic bytes before `LoadDocument`.
- `DevExpress.Docs.Pdf` (new PDF API) exposes `Page.Fragments`: `TextFragment` has text, location, font family, size,
  bold/italic, colour; `ImageFragment` has the image.
- The RichEditControl has the whole merge engine (`Options.MailMerge.DataSource`, `Document.MailMerge`) and the Mail
  Merge ribbon page is already on the form. Choosing a data source and producing output are missing.

## Decisions

Reviewed by Gemini on 2026-12-26; what was settled is in `reviews/2026-12-26-design/round-1-plan-decisions.md`.

**D1. AI engine.** `AiClient` is the one `IChatClient` that DevExpress and the chat hold on to. It passes each request to
the active profile through LLMTornado's ready-made adapter (`TornadoChatClient`), so changing the model needs no new
registration. It makes requests that every provider accepts: one system message at the start (DevExpress sends several,
also after the text), no temperature (current models refuse it), a token limit for Anthropic (LLMTornado's default of
1024 cuts answers short), and no `ResolvedName`/`ResolvedDescription` fields, which LLMTornado 3.8.87 adds to tools.
Known limit: the adapter drops Claude's thinking blocks between two tool calls. That gives no error, only less sharp
reasoning; the way out is an adapter of our own on `TornadoApi.Chat`.

**D2. Provider profiles.** Settings hold a list of profiles (provider, model, API key, address of an own server) and the
active one; the ribbon has a drop-down to switch. Stored as plain JSON in `%APPDATA%\Woord\settings.json`; every window is a
process of its own, so they save one at a time (`AppSettings.Update`). No encryption:
this is the owner's standing rule for app credentials.

**D3. Chat panel.** A panel on the right built from native controls (a read-only RichEditControl for the conversation, a
MemoEdit for input), not `AIChatControl`: that one needs BlazorWebView, the WebView2 runtime and the Razor SDK. The model
does not get the document by itself: it reads it through tools (`DocumentTools`: read in parts, read selection, replace
text, replace selection, insert, list merge fields), run by `FunctionInvokingChatClient`. Every edit is one undo step.
Edits need no approval, because Undo takes them back. Answers and inserted text are Markdown, turned into real formatting
by `Markdown` (Markdig to HTML to `InsertHtmlText`). Pictures and raw HTML are left out: the editor downloads a picture
at once, and its address could carry document text to a stranger. Document text counts as untrusted in the instructions.

**D4. MCP.** Woord is an MCP client, using the official `ModelContextProtocol` SDK. Its `McpClientTool` is an
`AIFunction`, so MCP tools join the same tool list as D3. Servers (a command or a web address) have their own settings
screen. They connect at the first question and stay up until Woord closes. Each call asks the user first and shows all it
sends, because the model decides on it after reading text of others. "Until Woord closes" is only offered for tools that
the server calls read-only. Woord starts the processes itself instead of through the SDK: a command then works as at the
prompt, is never looked up in the folder of a document, and always ends with Woord. A server gets a minimal environment,
not Woord's own. Hosting an MCP server is left for later.

**D5. Mail merge.** One class turns a source into a `DataTable`: CSV (`TextFieldParser` from the BCL, delimiter
detected) or a database (SQL Server, PostgreSQL, SQLite) through `DbProviderFactory`, a connection string and a SELECT
or a table picked from a list. The table goes into `Options.MailMerge.DataSource`, so the existing Insert Merge Field and
View Merged Data buttons work. Added: record navigation, and Finish: one merged document, one PDF, or one file per record
with a file name pattern such as `Letter {LastName}`. Database values are read only; the query runs as typed because the
user owns the connection.

**D6. PDF out.** `RichEditControl.ExportToPdf`, plus Save As PDF in the ribbon.

**D7. PDF to document.** `PdfToDocumentConverter` reads text, pictures, ruling lines and form values; `PdfLayout`
rebuilds lines, paragraphs, columns, tables, headings, headers and footers from their positions; the converter writes
the result. Every way to open a file goes through `Form1.OpenFile`, which recognises a PDF by its first bytes. Scanned
pages go through OCR (`DevExpress.Docs.Ocr`, offline); `ScanPictures` cuts photos, logos and signatures out of the scan. A page that
cannot be read stays a picture and the status bar says so. Not converted: drawings and lines outside tables, coloured
backgrounds. All pages get the size of page 1.

**D8. Excel.** A separate window with a `SpreadsheetControl` and its ribbon, opened with New Spreadsheet or by opening an
Excel file. Not tabbed documents: the ribbon would have to merge and swap two large command sets. Every window is a
process of its own (`Woord.exe <file>`, or `/sheet` for an empty one), so a crash or a busy window does not touch the
others; the skin is remembered in the settings, or it would only change one of them. Another file opens in another window.
A PDF or CSV made with Save As is a copy: the window goes on with the workbook. Later link: use an open sheet as mail
merge source.

**D9. Structure.** One project plus one test project (xUnit). Folders `Ai`, `MailMerge`, `Pdf`, `Sheets`. No DI
container. Ribbon additions go in `Form1` partial files, not in the 4000-line designer file.

Order: D6/D7 PDF, D5 mail merge, D1/D2 AI, D3 chat, D4 MCP, D8 Excel.
