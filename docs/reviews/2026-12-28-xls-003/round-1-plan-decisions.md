# Round 1, plan: decisions

Reviewer: Gemini (agy), conversation `e2b1dcb1-8988-4d37-9268-05a6bb205b6f`. 814 s, one run. Input 104,788 tokens (another 630,597 cached),
output 52,176. Not priced by the tool.

Result: 5 / 5 / 1 (blocking / should-fix / accepted risk).

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| F1 A formula that was saved without its result is read as empty | TAKEN | Calculates only when there is such a formula, so the results of Excel stay | `ExcelFile.Read` |
| F2 Times in the 1904 system, negative times and durations over 24 hours become a wrong date | TAKEN | What has hours but no day or year in its format, or a value below 1, is read as shown | `ExcelFile.Read(Cell)`, `Time` |
| F3 A file of another kind gives an exception, and a CSV is read as a workbook | TAKEN | The extension has to be one of Excel, and the exception gives the same message as a damaged file | `ExcelFile.Open` |
| F4 `Worksheet.Import` leaves out or changes values without a word | TAKEN, one part differently | Every value is converted first. A text that is too long is refused instead of cut off | `ExcelFile.Write` |
| F5 A name such as `Sales.2026` gets no extension and then opens as a document | TAKEN | `.xlsx` is added, and an existing file with that longer name is not overwritten | `Form1.SaveRecords` |
| F6 Merged cells: only the first record has the value | TAKEN | The records below get the value. To the right only the column names do: a remark over five columns is not five values | `ExcelFile.Merged` |
| F7 Chart sheets, and no visible sheet | TAKEN | | `ExcelFile.Read` |
| F8 Codes: leading zeros per cell or per format; percentages and amounts lose their format | TAKEN in part | The format decides, for postal codes and phone numbers too. Percentages and amounts stay numbers, or a chart could not use them: a letter shows 0.15 for 15%, as with Word itself. In the README | `Code` |
| F9 A third panel would lose the sheet, or mix up the file of two panels | TAKEN-DIFFERENTLY | No third panel: the one for a file shows a separator or a sheet | `DataSourceForm.ShowKind` |
| F10 The list of sheets: empty when opened, old after another file, no preview after Browse | TAKEN | The preview fills the list as well; another file empties it | `DataSourceForm` |
| F11 The target is open in another window of Woord | ACCEPTED-RISK | As agreed for every file in Woord. Open in Excel gives a message | |

Found while building: one cell far away makes a range with billions of cells, so only the cells that exist are read.
