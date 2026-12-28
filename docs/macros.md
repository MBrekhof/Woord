# Writing macros

A macro is a small C# program that works on the open document. This page says how to make one, what it can use, and what to watch
out for. [The examples](#examples) can be copied as they are.

A macro can do everything that you can do on your computer. Read one that you did not write before you run it.

## Your first macro

1. Choose **New** on the **Macros** page of the ribbon.
2. Give it a name, and type:

   ```
   Document.AppendText("Hello from a macro.");
   Print("Done");
   ```

3. Press **F5**. Woord saves the macro and runs it. What it prints appears below the code.
4. Press Ctrl+Z in the document. Everything the macro did is one step in Undo.

From then on the macro is in the list on the **Macros** page. **Run** there runs the macro you chose, **Edit** opens it.

| In the macro window | |
|---|---|
| F5 | save and run |
| Ctrl+S | save |
| Ctrl+Z | undo in the code, not in the document |

Macros are files in `%APPDATA%\Woord\Macros`, one `.csx` file each. Copy a file there to give somebody else your macro, or to put
it on another computer. You can change them in another editor too. They are never part of a document.

## What a macro can use

| Name | What it is |
|---|---|
| `Document` | the open document: its paragraphs, tables, sections, fields and text |
| `Editor` | the editor the document is in, a DevExpress `RichEditControl`: the options, export, the current file name |
| `Records` | the mail merge data as a `DataTable`, or `null` when none has been chosen |
| `Print(value)` | shows a value below the code |

You write statements straight away, without a class or a `Main`. Methods and classes of your own are allowed, and so is `await`.

These namespaces are there already: `System`, `System.Collections.Generic`, `System.Data`, `System.Drawing`, `System.IO`,
`System.Linq`, `System.Text`, `System.Text.RegularExpressions`, `System.Threading.Tasks`, `System.Windows.Forms`,
`DevExpress.XtraRichEdit` and `DevExpress.XtraRichEdit.API.Native`. For another one, start the macro with a `using` line.

All that `Document` can do is in the DevExpress documentation, under
[Document](https://docs.devexpress.com/OfficeFileAPI/DevExpress.XtraRichEdit.API.Native.Document).

## Rules that save trouble

- **Close what you open.** `BeginUpdateCharacters`, `BeginUpdateParagraphs`, `BeginUpdateHeader` and `BeginUpdateFooter` each need
  their `EndUpdate...`. Woord repairs the editor after a macro that forgets one, but do not count on the rest of that macro.
- **Do not set `Document.Text`.** It replaces the whole document: all formatting goes, and Undo with it. Use `ReplaceAll`, or change
  the ranges you need. When a macro does replace everything, Woord asks whether you want to keep the result.
- **Copy a list before you change it.** Write `Document.Paragraphs.ToList()` in a `foreach` that adds or removes paragraphs.
- **Positions move.** After you insert text, a number you noted earlier points somewhere else. Keep a range instead of a number, or
  work from the end to the start.
- **`Records` can be `null`.** Check that first in a macro that needs mail merge data.
- **Wait for what you start.** Put `await` before a task. Without it the task goes on after the macro, and what it changes is not in
  the same Undo step.
- **`using var` only works between braces.** Elsewhere the macro does not run: "; expected". Write
  `using (var file = File.CreateText(path)) { ... }` there, so that the file is closed.
- **Keep passwords out of a macro.** It is a plain text file. Ask for the password, as in
  [this example](#read-records-from-an-xaf-application).
- **`PostAsJsonAsync` and `GetFromJsonAsync` need a reference.** Put `#r "System.Net.Http.Json"` on the first line, and
  `using System.Net.Http.Json;` below it. The chat may not write `#r`, so its macros do without them.

## When something goes wrong

- **The macro does not run, and a line is underlined.** It has a mistake in it. The message below the code gives the line.
- **It stops halfway.** The message gives the line. What was done before that line stays; one Undo takes it back.
- **It never ends.** End Woord in Task Manager. The next time Woord starts, it offers the document as it was just before the macro.

## Have the chat write one

Ask for it in the chat, for example:

> Write a macro that puts every table in the document in Calibri 9 and makes the first row bold.

Woord shows you the macro. Nothing is saved or run until you press F5, so read it first. Say what the macro should do with a
document that has no tables, or where it should stop: the clearer the question, the better the macro.

## Examples

### Give all headings the same colour

```csharp
// A heading is a paragraph with an outline level, from 1 to 9.
var count = 0;
foreach (var paragraph in Document.Paragraphs)
{
    if (paragraph.OutlineLevel == 0) continue;
    var format = Document.BeginUpdateCharacters(paragraph.Range);
    format.ForeColor = Color.SteelBlue;
    Document.EndUpdateCharacters(format);
    count++;
}
Print($"{count} headings changed");
```

### Tidy up spaces

```csharp
// Two or more spaces become one, and spaces before a full stop or a comma go.
var many = Document.ReplaceAll(new Regex(" {2,}"), " ");
var before = Document.ReplaceAll(new Regex(@" +(?=[.,])"), "");
Print($"{many + before} places changed");
```

### Mark words

```csharp
// Gives each of these words a yellow background, wherever it is.
string[] words = ["draft", "confidential", "to do"];

foreach (var word in words)
{
    var found = Document.FindAll(word, SearchOptions.WholeWord);
    foreach (var range in found)
    {
        var format = Document.BeginUpdateCharacters(range);
        format.BackColor = Color.Yellow;
        Document.EndUpdateCharacters(format);
    }
    Print($"{word}: {found.Length}");
}
```

### Count words and find long sentences

```csharp
// Changes nothing, only prints.
const int Long = 30;

int Words(string text) => Regex.Matches(text, @"\w+").Count;

var all = Document.GetText(Document.Range);
Print($"{Words(all)} words in {Document.Paragraphs.Count} paragraphs");

foreach (var sentence in Regex.Split(all, @"(?<=[.!?])\s+"))
    if (Words(sentence) > Long)
        Print($"{Words(sentence)} words: {sentence.Trim()}");
```

### Capitals for the selection

```csharp
// Select the text first.
var selection = Document.Selection;
if (selection.Length == 0)
{
    Print("Select some text first.");
    return;
}
// Letter by letter, so that each keeps its own formatting.
for (var i = selection.Start.ToInt(); i < selection.End.ToInt(); i++)
{
    var letter = Document.CreateRange(i, 1);
    var text = Document.GetText(letter);
    var capital = text.ToUpper();
    if (capital != text && capital.Length == text.Length) Document.Replace(letter, capital);
}
```

### Page numbers in the footer

```csharp
// "Page 2 of 5", in the middle of the footer of every section. What is in the footer now goes.
foreach (var section in Document.Sections)
{
    var footer = section.BeginUpdateFooter();
    footer.Delete(footer.Range);
    footer.AppendText("Page ");
    footer.Fields.Create(footer.Range.End, "PAGE");
    footer.AppendText(" of ");
    footer.Fields.Create(footer.Range.End, "NUMPAGES");
    footer.Fields.Update();
    footer.Paragraphs[0].Alignment = ParagraphAlignment.Center;
    section.EndUpdateFooter(footer);
}
```

### A table of the mail merge data

```csharp
// Choose the data first, on the Data page.
if (Records == null || Records.Rows.Count == 0)
{
    Print("Choose the data first.");
    return;
}
var table = Document.Tables.Create(Document.Range.End, Records.Rows.Count + 1, Records.Columns.Count);
table.BeginUpdate(); // without this a table of 100 rows takes several seconds
for (var column = 0; column < Records.Columns.Count; column++)
{
    var title = Document.InsertText(table[0, column].Range.Start, Records.Columns[column].ColumnName);
    var format = Document.BeginUpdateCharacters(title);
    format.Bold = true;
    Document.EndUpdateCharacters(format);

    for (var row = 0; row < Records.Rows.Count; row++)
        Document.InsertText(table[row + 1, column].Range.Start, $"{Records.Rows[row][column]}");
}
table.EndUpdate();
```

### Fill in a template

```csharp
// Asks for a value for every [name in brackets] in the document, and puts it there.
using DevExpress.XtraEditors;

var names = Regex.Matches(Document.GetText(Document.Range), @"\[[^\[\]\r\n]+\]").Select(m => m.Value).Distinct();
foreach (var name in names)
{
    var value = XtraInputBox.Show($"Text for {name}", "Fill in", "");
    if (string.IsNullOrEmpty(value)) continue; // Cancel, or nothing filled in: leave it as it is
    Document.ReplaceAll(name, value, SearchOptions.CaseSensitive);
}
```

### Save a PDF with the date beside the document

```csharp
var file = Editor.Options.DocumentSaveOptions.CurrentFileName;
if (string.IsNullOrEmpty(file))
{
    Print("Save the document first.");
    return;
}
var pdf = Path.Combine(Path.GetDirectoryName(file)!, $"{Path.GetFileNameWithoutExtension(file)} {DateTime.Today:yyyy-MM-dd}.pdf");
if (File.Exists(pdf))
{
    Print($"{pdf} is already there.");
    return;
}
Editor.ExportToPdf(pdf);
Print($"Saved {pdf}");
```

### Read records from an XAF application

```csharp
// Signs in to the Web API and adds a line for every employee. Change the address, the user, the entity and the fields.
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using DevExpress.XtraEditors;

var address = "https://localhost:44319";
var userName = "Sam";

var edit = new TextEdit();
edit.Properties.UseSystemPasswordChar = true; // so that nobody can read it
var password = XtraInputBox.Show(new XtraInputBoxArgs { Caption = "Sign in", Prompt = $"Password of {userName}", Editor = edit, DefaultResponse = "" }) as string;
if (password == null) return; // Cancel

// No redirects: the password goes to this address and nowhere else.
var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri(address.TrimEnd('/') + "/") };
var login = await http.PostAsync("api/Authentication/Authenticate",
    new StringContent(JsonSerializer.Serialize(new { userName, password }), Encoding.UTF8, "application/json"));
login.EnsureSuccessStatusCode(); // stops here when the password is wrong
http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await login.Content.ReadAsStringAsync());

var answer = JsonDocument.Parse(await http.GetStringAsync("api/odata/Employee?$select=FullName,Email&$orderby=FullName"));
var employees = answer.RootElement.GetProperty("value").EnumerateArray().ToList();
foreach (var employee in employees)
    Document.AppendText($"{employee.GetProperty("FullName")}, {employee.GetProperty("Email")}\n");
Print($"{employees.Count} employees");
```

You do not need a macro to use such records in a mail merge, a chart or a table: choose *XAF application* under **Sources** on the
**Data** page. A macro is for what that cannot do, or for another API.
