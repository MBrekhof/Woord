# Woord

A word processor for Windows with an AI assistant, mail merge, PDF conversion and a spreadsheet window. Built on .NET 10,
WinForms and DevExpress 26.2.

![The chat has written a letter with a table and merge fields into the document](docs/images/chat.png)

## What it does

- **Chat about the document.** The assistant reads the open document and changes it when you ask. Every change is one step in
  Undo. Select text and right-click it to proofread, translate, summarize or rewrite it.
- **Your choice of model.** OpenAI, Anthropic, Google, Mistral, DeepSeek, Groq, xAI, Cohere, OpenRouter, or a server of your
  own such as Ollama or LM Studio.
- **MCP servers.** Give the chat extra tools to look things up outside the document. Woord shows what a tool is about to send
  and asks first.
- **Mail merge.** Take the records from a CSV file, SQL Server, PostgreSQL or SQLite, and browse through the letters. The
  result is one Word document or PDF, or a file per record.
- **PDF.** Export to PDF, or open a PDF as an editable document. Scanned pages are read with OCR on your own computer.
- **Excel.** Workbooks open in a window of their own.
- **Macros in C#.** Write one yourself on the **Macros** page, or ask the chat for one. The chat can only show you a macro; it
  runs when you press Run, and what it did is one step in Undo.

![Mail merge: the same letter for the second of four guests](docs/images/mail-merge.png)

The screenshots use made-up guests and a scripted demo model.

## Build and run

You need Windows, the .NET 10 SDK and a DevExpress licence. The packages come from nuget.org.

```powershell
dotnet build Woord.slnx
.\Woord\bin\Debug\net10.0-windows\Woord.exe
```

| Command | Opens |
|---|---|
| `Woord.exe` | an empty document |
| `Woord.exe <file>` | a document, PDF or workbook |
| `Woord.exe /sheet` | an empty workbook |

Run the tests with `dotnet test Woord.slnx`.

## Set up the assistant

Choose **Models** on the **AI** page, pick a provider, and fill in the API key and the model. When you use the assistant, the
text it reads goes to that provider. With a model on your own computer it stays there.

Woord keeps its settings in `%APPDATA%\Woord\settings.json`. API keys and database connection strings are in there as plain
text, so do not share that file.

## Macros

A macro is a C# script in `%APPDATA%\Woord\Macros`, never part of a document. It gets `Document`, `Editor` (the DevExpress
`RichEditControl`), `Records` (the mail merge data, or null) and `Print(...)`. This one makes the first paragraph bold:

```csharp
var format = Document.BeginUpdateCharacters(Document.Paragraphs[0].Range);
format.Bold = true;
Document.EndUpdateCharacters(format);
```

A macro can do everything that you can do on your computer, so read one that you did not write before you run it. The window
to write macros in needs the WebView2 Runtime, which comes with Windows 11.

## Limits

- A macro that never ends can only be stopped by ending Woord in Task Manager. The next time Woord starts, it offers the document
  as it was before the macro.
- Tasks and timers that a macro starts and does not wait for go on after it. What they change is not in the same Undo step.
- A converted PDF keeps text, tables, pictures, headings and columns, but not drawings or coloured backgrounds. All pages get
  the size of the first page.
- A PDF page that cannot be read stays a picture, and the status bar says so.

How it is built, and why: [docs/design.md](docs/design.md).
