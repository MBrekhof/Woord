# Woord

A word processor for Windows with an AI assistant, mail merge, PDF conversion and a spreadsheet window. Built on .NET 10,
WinForms and DevExpress 26.2.

![The chat has written a letter with a table and merge fields into the document](docs/images/chat.png)

## What it does

- **Chat about the document.** The assistant reads the open document and changes it when you ask. Every change is one step in
  Undo. With **Track Edits** on, its changes are tracked changes that you accept or reject one by one. Select text and right-click it to proofread, translate, summarize or rewrite it.
- **Charts.** "Make a bar chart of the table under Results", or "a pie chart of the number of customers per city" from your
  own data. It becomes a real Word chart, and the chat can change it: another type, another title, leave something out.

  ![A bar chart that the chat made of the table above it](docs/images/chart.png)

- **AI images.** "Put a picture of a harbour at dawn under the first heading." You read and correct the description, have the picture
  made, and insert it or have another one made. This needs an image model of Google, OpenAI or xAI.
- **Ask your data.** Ask the chat how many orders there were per region. It writes a query for a database on the **Data** page, you read it and run it, and
  the answer becomes a table or a chart. The AI provider sees the names of tables and columns, after you allow that, but not the records. A query of the chat can only read;
  a database account that may only read is still the safest.
- **Photos from the web.** **Web Photo** on the **Insert** page searches Openverse for photos with a licence that also allows use at work. The photo comes with
  a line that names its maker and licence. Openverse allows 10 searches a day.
- **Your choice of model.** OpenAI, Anthropic, Google, Mistral, DeepSeek, Groq, xAI, Cohere, OpenRouter, or a server of your
  own such as Ollama or LM Studio.
- **MCP servers.** Give the chat extra tools to look things up outside the document. Woord shows what a tool is about to send
  and asks first.
- **Data.** Keep a list of sources on the **Data** page: CSV files, sheets of Excel files, queries on SQL Server, PostgreSQL or SQLite, and the
  entities of an [XAF application](#data-from-an-xaf-application).
  Choose one to use its records in a mail merge or a chart, put them in the document as a table, or save them as an Excel file.
- **Mail merge.** Browse through the letters with the records of a source filled in. The result is one Word document or PDF, or a file
  per record.
- **PDF.** Export to PDF, or open a PDF as an editable document. Scanned pages are read with OCR on your own computer.
- **Excel.** Workbooks open in a window of their own.
- **Macros in C#.** Write one yourself on the **Macros** page, or ask the chat for one. The chat can only show you a macro; it
  runs when you press Run, and what it did is one step in Undo. [How to write one, with examples](docs/macros.md).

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

## Install and upgrade

```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

This builds Woord, puts it in `%LOCALAPPDATA%\Programs\Woord` and makes a shortcut in the Start menu. To upgrade, get the new code, close Woord
and run it again; your settings and macros stay. The version before it is kept beside it in `Woord.old`.

## Set up the assistant

Choose **Models** on the **AI** page, pick a provider, and fill in the API key and the model. When you use the assistant, the
text it reads goes to that provider. With a model on your own computer it stays there.

For a chart from a file or database, Woord does the calculations itself. The provider gets the names of the columns and
counts such as "14 groups from 200 rows", not the rows. (A filled-in letter on the screen is text that the assistant can read, with the
values of that one record in it.)

For pictures, choose **Image Model** on the same page and fill in a key of Google, OpenAI or xAI. The provider charges for every picture.
The chat writes the description, and nothing goes to the provider of the image model before you press Make.

Woord keeps its settings in `%APPDATA%\Woord\settings.json`. API keys, database connection strings and the passwords of XAF applications are in there as plain
text, so do not share that file.

## Macros

![A macro that colours the headings, with what it printed below the code](docs/images/macros.png)

Choose **New** on the **Macros** page, type C#, and press F5. This makes the first paragraph bold:

```csharp
var format = Document.BeginUpdateCharacters(Document.Paragraphs[0].Range);
format.Bold = true;
Document.EndUpdateCharacters(format);
```

[docs/macros.md](docs/macros.md) explains what a macro can use and which mistakes to avoid. It has ten examples to copy, among
them page numbers, tidying up spaces, filling in a template and reading records from an XAF application.

A macro can do everything that you can do on your computer, so read one that you did not write before you run it. Macros are
files in `%APPDATA%\Woord\Macros`, never part of a document. The window to write them in needs the WebView2 Runtime, which comes
with Windows 11.

## Data from an XAF application

Woord reads the records of an application made with DevExpress XAF when that has the
[Web API Service](https://docs.devexpress.com/eXpressAppFramework/403394/backend-web-api-service) with a login by user name and password (JWT). Under **Sources** on the
**Data** page choose *XAF application*, fill in the address and your login, and open the list of entities. You get what you may see in the application itself.

The filter is OData, for example `City eq 'Delft'`. Or give all the options, to choose the fields or to get those of a reference too:

```
$filter=Birthday gt 1980-01-01T00:00:00Z&$select=FullName,Birthday&$expand=Department($select=Title)&$orderby=FullName
```

The title of the department is then in the field `Department Title`. Of a list, such as the tasks of an employee, you get how many there are. Dates and times are as the
application shows them. Use `$select` to leave out a field that holds a picture or a file as text.

## After a crash

Woord keeps a copy of unsaved documents and workbooks and renews it every minute. When Woord was stopped before you could save, it offers
the copy the next time it starts. The copies are in `%APPDATA%\Woord\Recovery` and go away once you save, or close without saving.

## Limits

- A macro that never ends can only be stopped by ending Woord in Task Manager. The next time Woord starts, it offers the document
  as it was before the macro.
- Tasks and timers that a macro starts and does not wait for go on after it. What they change is not in the same Undo step.
- A converted PDF keeps text, tables, pictures, headings and columns, but not drawings or coloured backgrounds. All pages get
  the size of the first page.
- A PDF page that cannot be read stays a picture, and the status bar says so.
- A chart shows the numbers of the moment it was made. It does not follow the document, the file or the database.
- From an Excel file Woord reads a whole sheet, with the names of the columns in the first row that is not empty. Percentages and amounts come in as
  plain numbers, so a letter shows 0.15 for 15%.
- The chat can make a new picture, but not change one that is there.
- Charts are lost in OpenDocument files (.odt) and in old Word files (.doc) with a password.

## Licence

[MIT](LICENSE). This covers the code of Woord itself. DevExpress is a commercial product, and you need a licence of your own to
build with it. The code editor for macros is [Monaco](https://github.com/microsoft/monaco-editor) by Microsoft, also MIT; its licence
and notices are in `Woord/Macros/Monaco`.

More: [writing macros](docs/macros.md), and [how Woord is built, and why](docs/design.md).
