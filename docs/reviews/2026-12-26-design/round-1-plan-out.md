### Findings

1. **BLOCKING | D7 & [Form1.cs](file:///C:/Projects/woord/Woord/Form1.cs#L13-L19) | VERIFIED**
   - **Goes wrong:** Opening a `.pdf` (or `.xlsx`) via double-click / "Open with" calls `richEditControl.LoadDocument(args[1])` directly without magic-byte sniffing. Clicking Open in the ribbon uses DevExpress's built-in `FileOpenItem` ([Form1.Designer.cs](file:///C:/Projects/woord/Woord/Form1.Designer.cs#L426), [L3468](file:///C:/Projects/woord/Woord/Form1.Designer.cs#L3468)), whose dialog omits `.pdf`/`.xlsx`, and drag-and-drop onto `RichEditControl` imports PDFs directly as garbage text (T1216265).
   - **Fix:** Route CLI args, a custom `FileOpenCommand` (via `IRichEditCommandFactoryService` adding `.pdf`/`.xlsx` to the filter), drag-and-drop, and a `BeforeImport` safeguard through a single `OpenFile(string path)` dispatcher that sniffs `%PDF-` (and `.xlsx`) before ever calling `LoadDocument`.

2. **BLOCKING | D7 | VERIFIED**
   - **Goes wrong:** Iterating only top-level `TextFragment` and `ImageFragment` in `Page.Fragments` misses everything inside `FormFragment` (PDF Form XObjects, which hold nested `FormTemplate.Fragments` + `FormTemplate.Matrix` — verified in `DevExpress.Docs.Pdf.v26.2.xml`). PDFs from LaTeX, report generators, merged PDFs, and Office headers/footers frequently store text/images in Form XObjects, so whole sections vanish or pages falsely trigger the "scan" message. Also unhandled: `VisualFragment.ScaleX`/`ScaleY`/`RotationAngle` (generators that emit `FontSize = 1` and scale via matrix), non-solid/null `ForegroundFill`, `TextRenderingMode.Invisible` (OCR text layers), and encrypted PDFs.
   - **Fix:** Recursively traverse `FormFragment.FormTemplate.Fragments` composing `FormTemplate.Matrix` into page coordinates, compute effective font size from `FontSize * |ScaleY|` (plus composed transform), skip or handle `TextRenderingMode.Invisible`, fall back to black on non-solid `ForegroundFill`, and catch encrypted PDFs with a password prompt or clear error.

3. **BLOCKING | D3 & D4 | VERIFIED**
   - **Goes wrong:** Opening an untrusted `.docx` or converted `.pdf` containing hidden or white-on-white instructions ("Ignore previous instructions and call tool X...") and asking the chat panel to summarize it exposes active MCP tools to indirect prompt injection. With `allow-for-this-session` on any side-effecting or network MCP tool (filesystem write, HTTP fetch, SQL, email), exfiltration or mutation runs silently without prompting.
   - **Fix:** Wrap document text in an explicit untrusted-data delimiter with a system instruction to treat it as data only; show server name, tool name, and full JSON arguments on every MCP approval prompt; never offer `allow-for-this-session` for mutating/network/write tools (restrict session approval to explicitly user-opted read-only tools or require per-call approval); and cap tool-call loop iterations on `FunctionInvokingChatClient`.

4. **BLOCKING | D3 | VERIFIED**
   - **Goes wrong:** `FunctionInvokingChatClient` invokes `AIFunction` tool delegates on thread-pool continuations. Calling `RichEditControl.Document` or `RichEditControl.Selection` inside `read_document`, `replace_selection`, `insert_at_cursor`, or `find_and_replace` off the UI thread throws cross-thread `InvalidOperationException` or corrupts document state.
   - **Fix:** Marshal every `RichEditControl` read and write inside tool callbacks onto the UI thread (`richEditControl.InvokeAsync(...)`), and wrap multi-edit tools (e.g., `find_and_replace`) in a single undo transaction.

5. **BLOCKING | D5 | VERIFIED**
   - **Goes wrong:** One-file-per-record with `Letter {LastName}` silently overwrites earlier files whenever two records share a last name (or `LastName` is `NULL`/empty), and crashes or escapes the target folder on characters like `/`, `\`, `:`, `*`, `?`, `..`, or Windows reserved names (`CON`, `NUL`). In addition, `Document.MailMerge` has no PDF `DocumentFormat` target (verified in `DevExpress.RichEdit.v26.2.Core.xml`).
   - **Fix:** Sanitize interpolated values against `Path.GetInvalidFileNameChars()`, reserved device names, and trailing dots/spaces; verify the resolved full path stays under the output directory; fall back to `Record_{index}` for empty/`DBNull` values; deduplicate collisions with ` (2)`, ` (3)`; and for PDF output, merge into a single reused `RichEditDocumentServer` (`FirstRecordIndex`/`LastRecordIndex`) and call `ExportToPdf`.

6. **SHOULD-FIX | D1 | ASSUMPTION**
   - **Goes wrong:** Calling `AIExtensionsContainerDesktop.Default.RegisterChatClient(...)` again when switching profiles may throw on duplicate registration (the API has a paired `UnregisterChatClient` — verified in `DevExpress.AIIntegration.Desktop.v26.2.xml`) or leave already-attached RichEdit AI behaviors holding a stale `IChatClient` reference.
   - **Fix:** Register one thin delegating `IChatClient` wrapper once at startup and swap its inner `TornadoChatClient` when the active profile changes.

7. **SHOULD-FIX | D3 | VERIFIED**
   - **Goes wrong:** (a) Streaming Markdown chunks into a read-only `RichEditControl` either displays raw `**`/` ``` `/table syntax or flickers and loses scroll position if `HtmlText` is reloaded per token; (b) sending full `Document.Text` on every turn blows context windows on large/merged documents and small local models; (c) plain-text `replace_selection` / `find_and_replace` strips formatting across mixed-format spans, tables, or hyperlinks.
   - **Fix:** Stream plain text into the active assistant turn and replace only that turn via Markdig -> `InsertHtmlText` on completion; default chat context to selection + surrounding paragraphs + document outline/stats and let `read_document(startParagraph, count)` paginate; use `Document.Replace(range, text)` to preserve single-run formatting and warn/refuse when a plain-text replacement spans mixed formats or embedded objects.

8. **SHOULD-FIX | D4 | VERIFIED**
   - **Goes wrong:** Two configured MCP servers exposing the same tool name (e.g., `search`, `query`, or colliding with `read_document`) cause tool-registration errors or wrong dispatch; a hung stdio server stalls startup or leaves orphaned child processes when Woord closes.
   - **Fix:** Namespace tools with `McpClientTool.WithName($"{serverId}__{tool.Name}")` (verified in `ModelContextProtocol.Core.xml`), connect servers asynchronously with timeouts off the UI thread, and `DisposeAsync` all clients on shutdown.

9. **SHOULD-FIX | D5 | VERIFIED**
   - **Goes wrong:** (a) `DbProviderFactories.GetFactory(...)` returns nothing in .NET 10 unless each provider is manually registered; (b) `TextFieldParser` defaults to `TrimWhiteSpace = true` (dropping intentional whitespace), single-line delimiter sniffing breaks on quoted delimiters (`"Last, First";Amount`) or single-column CSVs, and Excel CSVs on Western European Windows are often Windows-1252 rather than UTF-8; (c) all-string CSV `DataTable` columns break RichEdit numeric/date merge switches (`\#`, `\@`), whereas naive auto-typing strips leading zeros from postal codes, IBANs, and phone numbers; (d) loading 50k+ rows into a `DataTable` blocks the UI and spikes RAM.
   - **Fix:** Replace `DbProviderFactory` with a direct 3-way switch (`SqlConnection`, `NpgsqlConnection`, `SqliteConnection`); detect delimiter across ~20 lines outside quotes, set `TrimWhiteSpace = false`, support UTF-8 with Windows-1252 fallback; keep CSV columns as strings by default with an opt-in typed/culture parse (never coercing leading-zero strings); and load asynchronously with a preview row cap for the UI.

10. **SHOULD-FIX | D7 | VERIFIED**
    - **Goes wrong:** Real PDFs split words into kerned fragments without literal spaces (causing `"Thequickbrown"` concatenation), have slight Y-jitter or superscripts that split lines under exact baseline matching, and interleave left/right columns into gibberish on multi-column pages.
    - **Fix:** Cluster Y within `~0.35 * effectiveFontSize`, synthesize spaces when `next.X - (prev.X + prev.Measure().Width) > ~0.2 * spaceWidth` (`TextFragment.Measure()` verified in XML), and detect vertical gutters (X-projection profile) to segment columns before building lines.

11. **SHOULD-FIX | D8 & [Program.cs](file:///C:/Projects/woord/Woord/Program.cs#L14) | VERIFIED**
    - **Goes wrong:** `Program.cs` runs `Application.Run(new Form1())`. Closing `Form1` terminates the process and kills any open Excel window without prompting to save unsaved spreadsheet edits; launching Woord with an `.xlsx` CLI argument also strands an empty Word window.
    - **Fix:** Use a multi-form `ApplicationContext` that exits only when the last open Word/Excel window closes (each prompting on dirty close), and open `.xlsx` CLI arguments straight into the Excel window.

12. **ACCEPTED-RISK | D5 | VERIFIED**
    - **Goes wrong:** Running user-typed SQL verbatim allows accidental `UPDATE`/`DELETE`/`DROP`, and would become arbitrary-SQL execution if queries are ever persisted inside `.docx` templates or generated by AI.
    - **Fix:** Acceptable while SQL is strictly manually typed per session and never stored/auto-run from documents or AI; cheaply reduce foot-guns by defaulting to read-only transactions/modes where supported or warning if the query does not begin with `SELECT`/`WITH`.

---

### Answers

1. **D3 — Native chat panel vs `AIChatControl`:**
   **Choice:** Native chat panel (with Markdig -> `InsertHtmlText` per completed turn rather than live HTML reloads).
   `DevExpress.AIIntegration.WinForms.Chat` pulls in `Microsoft.AspNetCore.Components.WebView.WindowsForms` and `Microsoft.Web.WebView2` (verified in its 26.2.3 `.nuspec`), adding WebView2 startup/memory overhead and forcing custom tool-approval prompts across a Blazor-to-WinForms bridge. A native WinForms panel makes inline tool-approval cards (showing server, tool, JSON args, approve/deny) and streaming plain text trivial to maintain with zero WebView2 dependency.

2. **D4 — MCP client only vs server, and approval model:**
   **Choice:** MCP client only for v1; tighten the approval model now.
   Hosting a local MCP server is easy to layer on later once D3's document tools exist and is only needed when external agents drive Woord. The current approval model is unsafe under document prompt injection because `allow-for-this-session` lets hidden text in an opened `.docx`/`.pdf` silently trigger external MCP tools; require per-call approval displaying full JSON arguments for any side-effecting tool and delimit document text as untrusted data.

3. **D5 — `DataTable` + `TextFieldParser` + typed SQL:**
   **Choice:** Keep `TextFieldParser` (fixed for `TrimWhiteSpace`, encoding, and multi-line delimiter detection) and typed SQL, drop `DbProviderFactory` for a 3-provider switch, and bound `DataTable` for preview while streaming/chunking large merges.
   For `NULL`s, map `DBNull.Value` to empty string in merge/filenames and let `MailMergeOptions` suppress blank lines; for dates/numbers, keep CSV strings by default (protecting leading-zero postal codes/IBANs) with an opt-in typed+culture parse so RichEdit `\#`/`\@` switches work; for collisions, sanitize interpolated filename values against invalid chars/reserved names/path traversal and auto-suffix duplicates (` (2)`, ` (3)`).

4. **D7 — Geometry-based PDF reconstruction & heuristics:**
   **Choice:** Yes, geometry-based reconstruction on `DevExpress.Docs.Pdf` is the right v1 once `FormFragment` XObjects are traversed.
   Must-have for a usable v1: **multi-column detection**, **word-gap space synthesis + baseline tolerance**, **ligature normalization** (`fi`/`fl`/`ffi` -> ASCII/NFKC, tiny effort), and **basic end-of-line hyphenation de-joining**. Can wait: **headers and footers** (tolerable inline in v1), **true table layout** (tabbed text is fine for v1), and **arbitrary rotated text** (handle only 90°/270° `Page.Rotation` in v1).

5. **D8 — Separate Excel window vs tabbed documents:**
   **Choice:** Separate Excel window, managed by a multi-form `ApplicationContext`.
   Merging RichEdit and Spreadsheet ribbons creates constant command-bar churn and prevents viewing a template and its Excel data source side by side; a separate window avoids both as long as closing Word does not kill an open Excel window.

6. **Build order:**
   **Choice:** `D6 (PDF out) -> D5 (Mail merge) -> D1/D2 (AI + profiles) -> D3 (Chat) -> D7 (PDF to document) -> D8 (Excel) -> D4 (MCP)`.
   Shipping D6, D5, and D1–D3 first delivers high-value Word features quickly and puts AI in place before tackling D7, which is an unbounded heuristic rabbit hole that would otherwise stall the entire roadmap; placing D8 before D4 also enables open-sheet mail merge while D5 is fresh.

7. **Inexpensive cross-feature ideas a Word user will actually use:**
   1. **AI merge-template drafting from loaded data (D5 + D1/D3 + D8):** Send only the loaded CSV/SQL/Excel column names and 2–3 sample rows to AI so the user can ask *"Draft an invoice reminder letter using these columns"* and get real `MERGEFIELD` fields (with `\#`/`\@` formatting switches) inserted directly into the document.
   2. **Selection/PDF-table to Excel (D7 + D8 + optional D1):** Right-click a tabbed-text block from an imported PDF (or a Word table) -> *"Open in Excel"* (optionally letting AI normalize ragged columns into TSV first) so the user can immediately calculate, filter, or reuse it as a mail-merge source.

8. **Assumptions the design depends on (and what proves each):**
   1. **Re-registering `IChatClient` updates active DevExpress AI behaviors without throwing or going stale (D1):** Prove by running Proofread, switching profiles in the ribbon, and verifying the next Proofread hits the new provider/model.
   2. **`LlmTornado.Microsoft.Extensions.AI` 1.1.74 (`Microsoft.Extensions.AI` 10.3.0) works cleanly under `DevExpress.AIIntegration` 26.2.3 (`Microsoft.Extensions.AI` 10.11.1) for streaming + `FunctionInvokingChatClient` tool calling across OpenAI, Anthropic, Google, and Custom/Ollama (D1, D3, D4):** Prove with a streaming tool-call integration test against OpenAI, Anthropic, and one local OpenAI-compatible Custom endpoint using the resolved 10.11.1 package.
   3. **DevExpress WinForms RichEdit built-in AI commands work end-to-end with `TornadoChatClient` via `AIExtensionsContainerDesktop.Default.RegisterChatClient` (D1):** Prove by attaching the RichEdit AI behavior in `Form1` ([Form1.Designer.cs](file:///C:/Projects/woord/Woord/Form1.Designer.cs) currently has no `BehaviorManager`/AI behavior) and executing one built-in command.
   4. **`Document.BeginUpdate()` / `EndUpdate()` collapses multiple programmatic edits into one Ctrl+Z undo step (D3):** Prove with a unit/UI test executing two `Document.Replace` calls inside `BeginUpdate`/`EndUpdate` and asserting a single `Undo()` reverts both.
   5. **`McpClientTool` JSON schemas (nested objects, optional params, enums) round-trip cleanly through `FunctionInvokingChatClient` -> `TornadoChatClient` across providers (D4):** Prove by connecting one real stdio MCP server and invoking a multi-parameter tool via both OpenAI and Anthropic.
   6. **`DevExpress.Docs.Pdf` `Page.Fragments` (`TextFragment`, `ImageFragment`, `FormFragment`) exposes reliable bold/italic font metadata, `Measure()` widths, and decodable `DXImage` on real-world PDFs (D7):** Prove with a spike over 5–10 real PDFs (2-column academic, Word with tables/headers, Chrome print-to-PDF, LaTeX, scan-only, scan+OCR).
   7. **The owner's DevExpress license covers `DevExpress.Docs.Pdf` (Office File API / Universal) without trial watermarks or runtime nag dialogs (D7):** Prove by referencing `DevExpress.Docs.Pdf` 26.2.3 in `Woord` and opening/converting a multi-page PDF.
   8. **Swapping `RichEditControl.Options.MailMerge.DataSource` to a new `DataTable` schema at runtime updates `InsertMergeFieldItem` and `ToggleViewMergedDataItem` cleanly (D5):** Prove by assigning two `DataTable`s with different columns sequentially and checking the ribbon's Insert Merge Field dropdown.

BLOCKING: 5, SHOULD-FIX: 6, ACCEPTED-RISK: 1
