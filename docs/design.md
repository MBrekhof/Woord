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
- An editor drops the charts of a document while loading it, unless `OfficeCharts.Instance.ActivateWinFormsCharts()` ran before
  the editor was created. The constructor of `Form1` does that; another way to start Woord has to do it too.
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
text, replace selection, insert, list merge fields; charts in D11, pictures in D12), run by `FunctionInvokingChatClient`. Every edit is one undo step. A protected
document is only read: the document API of DevExpress looks at no protection, so `OnUiThread` does.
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

**D6. PDF out.** `RichEditControl.ExportToPdf`, plus Save As PDF in the ribbon. Both make a copy: the window goes on with the document, which is
not saved by it (chosen by Martin). Plain text, RTF and HTML do become the document, as in the editor of DevExpress.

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

**D9. Structure.** One project plus one test project (xUnit). Folders `Ai`, `Macros`, `MailMerge`, `Pdf`, `Sheets`. No DI
container. Ribbon additions go in `Form1` partial files, not in the 4000-line designer file.

**D10. Macros.** A macro is a C# script (`.csx`) of the user in `%APPDATA%\Woord\Macros`, run by Roslyn
(`Microsoft.CodeAnalysis.CSharp.Scripting`) against the open document. Never stored in or read from a document: a macro can
do everything the user can, there is no sandbox. It sees `Document`, `Editor`, `Records` (the mail merge data, or null)
and `Print(...)`. DevExpress can only read and remove VBA macros, not run them.

- *Running.* On the UI thread, one at a time, never while a merge or a conversion is going. Woord swallows keys and the
  mouse for its own windows and refuses to close until the macro is done. The browser of the code window is another
  process and escapes that, so after a run the page gets a mark that it sends back, and the keys that arrive before the
  mark do not count. It does not disable the editor, as other long actions do: the commands of a disabled editor do
  nothing, without an error. The run is wrapped in `Document.BeginUpdate`, which makes it one undo step. A macro that
  stops between a Begin and its End (an exception after `BeginUpdateCharacters` is enough) leaves the editor without undo
  and later crashing. So `EditorLocks` notes the three counters involved (control, document model, undo history) before
  the run and puts them back after it. The model is an internal member; the tests fail when an upgrade changes it.
- *Replacing everything.* `Document.Text = ...`, loading a file and New throw the undo history away, and the document then counts
  as saved. Woord notices that the history is another object, marks the document as changed, and asks whether to keep the new
  text or go back.
- *Recovery.* A loop without end freezes the window and cannot be stopped from outside. So each run starts with a new copy of the
  document, the same one that autosave keeps (D14), and that copy stays as it is until the macro is done.
- *Editor.* Monaco in WebView2, with C# colours and the compile errors underlined; no IntelliSense. Chosen by Martin over a
  plain text box. Monaco comes along in `Woord/Macros/Monaco` (18 files of 0.58.0, 5 MB), so nothing is downloaded.
- *Chat.* The tool `write_macro` checks what the model wrote and shows it in the macro window. It never saves or runs it: the
  model may have been misled by text in a document, so the user reads it and presses Run. Checking stops at the messages of
  the compiler, because loading the result already runs a module initializer. Refused are `#r` and `#load`, which open
  files while compiling, and what the user cannot see: very long lines and invisible characters. A macro window that is
  already open does not change by itself, or the user could run something else than what they just read.
- *Left out.* A recorder, converting VBA, macros that start by themselves, macros for the spreadsheet window.

**D11. Charts through the chat.** A real Word chart (`Document.Shapes.InsertChart` with its data sheet), made and changed with three
tools: `insert_chart` (numbers that the model read in the document, as a Markdown table), `insert_data_chart` (columns and a
calculation; Woord calculates from the records of the mail merge) and `change_chart`. No refresh, no link to the source.

- *What the provider gets.* The answers of these tools hold counts and names of columns, never a value or the name of a group, and
  no messages of DevExpress or .NET, which may quote one (`ChartException` is what may pass). `read_document` shows
  `[chart 2: line, "Revenue"]`: a title that refers to a cell is left out, because that cell may hold a value.
- *The axis.* Columns, bars and areas start at 0, because the reader compares their length. DevExpress starts just below the lowest value when all are close
  together. A line may start higher, and so may a chart with negative values.
- *Changing.* DevExpress keeps a change to an existing chart out of Undo and out of `Modified`. So the chart is copied to a
  document of its own, changed there, and put in the place of the old one. That is one undo step, and a change that fails
  leaves the document alone.
- *Numbers written as text* (every CSV) are read strictly and one way for the whole column: as Windows is set, else with
  its decimal sign, else with the other one. .NET itself reads `10.5` as 105 on a Dutch Windows. When a column fits more than one
  way (`1.234`), the answer tells the user to check. One value that is no number stops the chart, so nothing is skipped silently.
- *Leaving something out* removes the row or column from the data sheet, because Word shows that sheet. It is refused when the
  sheet has formulas, hidden rows or an unusual layout; then the chart needs all new numbers.
- *Limits.* 50 groups, or 1000 points in a scatter. A pie shows one series, so more are refused.

**D12. AI images through the chat.** The tool `insert_image` shows a window with the description that the chat wrote. The user corrects it and
presses Make; `ImageMaker` has a separate image model make the picture through LLMTornado; Again makes another one, Insert puts it in
the document. An image model of its own (`ImageProfile` in the settings), because Claude has none and an image model cannot chat.

- *What the provider gets.* Exactly what is in the box, and nothing before Make: the chat has read the document, so its text can be in the
  description. Invisible characters show as `\uXXXX`, white space is taken together, and the number of characters is above the box.
- *What comes back.* Only PNG or JPEG data that can be read. An address in the answer is not followed. Errors show in the window; the
  chat model only hears that the user closed it.
- *The key.* LLMTornado puts the headers of a request, with the key, in the message of its exceptions. `AiClient.Readable` cuts that off,
  for the chat as well, and gives no inner exception.
- *Place and size.* As for a chart: a paragraph of its own, one undo step. As wide as the text, but at most half its height on the page. The
  place is looked up before the window opens, so nobody pays for a picture that has nowhere to go, and again after it. The picture goes straight
  into the document: by way of a document of its own, DevExpress would replace the theme of this one, outside Undo.
- *Models.* LLMTornado 3.8.87 cannot use `gemini-nano-banana-3` yet, and sends an empty request to other providers than these three.

**D13. Saving.** Both controls of DevExpress empty the file and then write into it, so a full disk or a lost connection would cost the user
the old file as well. `SafeFile.Write` writes beside the file and swaps the two once the new one is whole and on the disk. Save, Save As,
Export to PDF and the output of the mail merge go through it.

- *When swapping is refused* (someone has the file open, or the folder takes no new files) the finished file is copied into the old one.
  If that breaks off halfway, the message says where the whole one is.
- *A stream, not a temporary name.* A workbook can have its own name in it, HTML has a folder with pictures named after it, and
  DevExpress takes the name of a `FileStream` for the title of a PDF.
- *The dialog* is still the one of the control, called through `DocumentExportHelper`. The Word window needs the internal
  `SaveDocumentToStream`; the public ones know neither the path nor that it is a Save As.
- *Not covered.* A macro that calls `Editor.SaveDocument` itself, exports from Print Preview, and the pictures beside an HTML file.

**D14. Autosave.** Every window keeps one copy of its unsaved work in `%APPDATA%\Woord\Recovery` and renews it every minute. The copy goes when the
document is saved, or closed by a user who has answered the question about saving. It is not a history of versions.

- *Whose copy.* The window holds the file open. A copy that nobody holds belongs to a window that was killed, and the next window that starts
  asks about it. Its own kind opens there, everything else in another window (`Woord.exe /recover <copy>`).
- *Without a trace.* A normal save raises the revision number of a document, and commits what is being typed in a cell. The copies are written one
  level lower: the internal `SaveDocumentCore` in the Word window, `OpenXmlExporter` and `XlsmExporter` in the Excel window.
- *When.* The Word window tells of every change. The Excel window does not (adding a sheet raises no event), so there a copy is made every
  minute as long as the workbook is not saved. All of it runs on the UI thread, so after a slow copy the next one waits longer.
- *A recovered document* has no file name, so Save asks for one: the original is not overwritten unseen. A copy that cannot be opened stays.
- *Not covered.* The last minute, and what is being typed in a cell.

**D15. Data.** The settings hold a list of named sources (`DataSources`), each a CSV file, a sheet of an Excel file, or a connection with its query. A window has the records
of one source loaded, and the mail merge, the charts, the macros and *As Table* all use those. The one source from before is taken over at loading.

- *What the ribbon shows* is the source of the records in this window, not the one used last: records never stand under the name of another
  source. A source that has been changed since shows as no choice.
- *Reading* happens when the user chooses a source, never at the start. When it fails or finds nothing, the old records stay. When it
  works, the chat stops, because it was busy with the old ones.
- *As Table* gets a paragraph of its own, as a chart. `Document.Tables` looks at nothing, so the Table button of the editor is asked whether a table
  is allowed there. Right after another table DevExpress would make one of the two. A table is filled between `BeginUpdate` and `EndUpdate` of the
  table itself; without that 100 rows take 8 seconds. At most 1,000 rows and, for Word, 63 columns.
- *An Excel file* is read by `Workbook` (DevExpress.Document.Processor), in the background and also while Excel has it open. Numbers and dates stay what
  they are, for charts. What would lose its meaning is read as shown: codes with zeros in front, phone numbers, times and errors. The number
  format decides that, so a column of postal codes is all text. Merged cells count for every record below. Only cells that exist are visited: one
  cell far away makes a range of billions.
- *As Workbook* saves first and then opens, so there is no temporary file with data to clean up. `Worksheet.Import` leaves out or changes what a cell
  cannot hold (a date before 1900, more than 15 digits, a quote in front), so `ExcelFile.Write` turns that into text first.
- *Not covered.* Refreshing a table that is in a document (not wanted), and two windows that edit the list at the same time: the last one wins.

**D16. Edits of the chat as tracked changes.** The button *Track Edits* on the AI page, off at first, makes every edit of the chat a tracked change
with *Woord AI* as author. `DocumentTools.Change` turns tracking and the author on for the edit and puts both back, before the update of the
document ends: tracking is saved in the document.

- *Formatting is never tracked* by an edit, also when the user is tracking. DevExpress finds formatting that nobody changed: a list item that gets a
  paragraph after it loses its bullet when that paragraph is rejected. `Document.TrackChanges.TrackFormatting` cannot be set in 26.2.3 (it
  assigns its own old value), so the internal options of the model are used.
- *Reject must give the old document.* DevExpress gives a paragraph the style of what is removed in front of it or inserted in it, and without tracked
  formatting nothing brings that back. So `Change` notes the style and list of every paragraph that is there after Reject (`Old`), and puts back what the
  edit overwrote (`PutBack`). Not for a blank paragraph, because new text can have gone in there with a format of its own.
- *Removed text is still in the document*, so a place in a paragraph says nothing about what is in front of it or after it: ask `HasText`
  or `IsEmpty`. Searching happens as in Simple Markup, or the editor also finds what was removed. New text never goes inside a link, field or table row
  that was removed (`Outside`): Accept would take it along.
- *A paragraph that becomes a heading, a list or a table* stays as it was, crossed out, with the new blocks in front. Its mark goes too, so that Accept
  leaves no empty line. Not where DevExpress would damage what follows: at the end of the document or of a cell, before a table, and when the mark
  itself is a tracked insertion. There an empty line stays.
- *Not covered.* The commands in the context menu, macros, and *As Table*: the user starts those.

**D17. Icon and splash screen.** `Woord.ico` is the icon of the program and of both windows, `Woord.svg` the same drawing for the splash screen; the other
candidates are in `docs/icons`. The splash screen shows only when no other Woord is open, because every window is a process of its own. It closes as soon
as the window is visible, not at `Shown`: there the window can ask something, and the question would be behind it. It lives in a thread of its own and is
in `Application.OpenForms`, so never look for the window with `OpenForms[0]`. It costs 0.4 s: the window comes after 2.9 s instead of 2.5 s.

**D18. Photos from the web.** *Web Photo* on the Insert page searches Openverse; the user picks a photo, and Woord puts it in the document with a credit line
that links to its page and its licence.

- *What goes out.* The words in the box when the user presses Search, to api.openverse.org. The thumbnails come from there too. The site of a photo is asked only for the
  photo that the user inserts, and only over https, also after a redirect. No cookies; the program calls itself `WordProcessor/1.0`, not Woord. The chat has
  no part in it: its instructions only tell it to point the user to the button.
- *The limits.* Without a key Openverse allows 10 searches a day from one internet connection, and *More* is one too. So an error never empties the window, and the place in the
  document is checked before it opens. A free key needs a name and an e-mail address; Woord does not use one.
- *The licence.* Only photos that may be used commercially and changed. The credit line follows what Creative Commons asks: title, creator, licence, links, and
  *resized* when Woord made the photo smaller. Openverse wants to be named in the window, with the words that it does not endorse the program.
- *The photo.* At most 40 MB and 100 million pixels, looked at before it is unpacked. A JPEG of at most 2,400 pixels that is upright stays as it is; everything else
  is drawn again as a JPEG, because Word and GDI+ do not agree about EXIF, CMYK and transparency. The colour profile goes along: GDI+ would turn the colours into those of the screen.
- *In the document.* As text and hyperlinks, never as HTML or Markdown: titles are written by anyone. `Hyperlinks.Create` gives back the last link of the document,
  not the new one.
- *Known.* Openverse often has no thumbnail for a photo of Wikimedia; the window says *No preview* then.

**D19. Questions to a database.** The chat writes a query (`ask_data`), `QueryForm` shows it, the user can change it and runs it, and the answer goes in the document as a table or a
chart. Only for the sources of the Data page that are a database.

- *Only reading.* A rollback is no protection against `COMMIT; DROP TABLE x`, and a model can write that after reading a document of someone else. So `AskAsync` lets
  the database refuse. SQLite: an authorizer that allows selecting and nothing else, because opened for reading it still writes a copy with `VACUUM INTO`.
  PostgreSQL: a transaction that only reads, and the query as one command of a batch, of which the server takes one statement; COPY is stopped by the first word.
  SQL Server cannot do this, so the parser of Microsoft (ScriptDom) has to find one SELECT, with only kinds of tables from a list. A function that does more by itself gets through;
  the window says so, and an account that may only read prevents it.
- *What the provider gets.* The names of tables and columns, after the user has allowed that for this model and this connection, until Woord closes. Then the query is its own. About the
  answer it hears how many rows and columns there are. An error of the database can quote a value, so only an error from compiling the query can go back, when the user presses *Let
  the chat correct it*. What has been inserted is part of the document, and the chat can read the document.
- *Wrong answers that look right.* The records on show always belong to the query on show. A chart needs every name in the first column once.
- *The records of the window* for the mail merge stay as they are.
- *Tested* against a real SQL Server (LocalDB) and PostgreSQL 17 by hand; the tests in the repo have only SQLite and the parser.

**D20. An XAF application as data source.** `XafApi` signs in at the Web API of an XAF application and reads one entity with OData; the records go the way of those of any other source.
The answers were measured on the MainDemo of DevExpress 26.2.3; see `docs/plans/2026-12-28-xaf-source.md`.

- *The password and the token* go to the address of the source and nowhere else: no redirects, the entity has to be a plain name, and of the link to a next page only the query counts. A link
  that does not fit is an error, never fewer or other records. Woord signs in once for every reading and never tries again by itself, because XAF locks an account. The password is plain text in the
  settings, and only of a source of this kind.
- *Fields* are those of all records together: XAF leaves out what the user may not see, so records differ. What `$expand` brings in gets the name of the reference in front. A list gives its number.
- *Kinds of values* are decided for a whole column, because JSON does not tell a date from text, and the grid cannot sort a column with several kinds of numbers. With `odata.metadata=full` the
  server tells them, in an answer that is 3 to 10 times as large.
- *Dates* are the time as the server writes it, without its offset: that is the one that the application shows. Midnight on the first day of the year 1 is empty.
- *The first 100* for a preview is what the template of XAF allows (`EnableQueryFeatures(100)`). When an application allows fewer, Woord asks for all of them and shows the first.
- *Not covered.* Other logins, services that are not XAF, and the captions of fields and enums. The chat has no part in this source: it writes SQL.

Order: D6/D7 PDF, D5 mail merge, D1/D2 AI, D3 chat, D4 MCP, D8 Excel.
