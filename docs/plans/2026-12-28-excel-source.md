# XLS-003: an Excel sheet as source, and records as a workbook

Approved by Martin on 2026-12-27: a sheet of an Excel file can be a source in the list of the Data page, so also for the mail merge and the charts. The
result of a query can be opened as a workbook. Not in this card: a chat in the spreadsheet window.

## Measured (26.2.3, package DevExpress.Document.Processor, in a console program)

- `Workbook` reads xlsx, xls and xlsb in a background thread. 50,000 rows of 8 columns: 0.6 s to load, 0.2 s to read cell by cell.
- While Excel has a file open, `File.ReadAllBytes` fails; a stream that shares reading and writing works.
- `GetDataRange` gives the cells with a value. `GetUsedRange` counts cells that only have a colour as well.
- A cell gives a `double`, `DateTime`, `bool` or `string`. A code such as 0007 comes back as 7, a time as a date in 1899, `#DIV/0!` as an object.
- A formula gives the value that was saved with it.
- `LoadDocument` returns false for a file with a password and for a file that is no workbook, and tells why in `InvalidFormatException`.
- `Worksheet.Import` writes a `DataTable`: 50,000 by 8 in 1.1 s, and 0.7 s to save. Text that starts with `=` stays text. Bytes are skipped.

## Change

**The source.** `SourceKind.Excel`, shown as *Excel file*, with `FilePath`, `HasHeader` (both there already) and a new `Sheet`. An empty `Sheet` means the
first one that is visible.

- The records are the cells of `GetDataRange`; the first row has the names when *The first row has the column names* is on. Rows without a value are
  skipped, as in a CSV.
(What changed after the review of this plan is in `docs/reviews/2026-12-28-xls-003/round-1-plan-decisions.md`: merged cells, codes by their format, formulas
without a result, one panel for both kinds of file.)

- A number stays a number and a date a date, so that charts and *As Table* work. As shown in Excel, so as text: a time without a date, an error, and
  a number of which the format adds zeros in front.
- A sheet that is not there any more, a password, and a file that is no workbook each give a message of their own.
- Hidden sheets are not in the list, but a sheet that was chosen and is hidden later is still read. Hidden rows and columns are read as well.

**The window.** For an Excel file: File, Sheet (a list, filled when a file is chosen or the list is opened) and the box about the first row. A panel of
its own next to those for a CSV and a database. Choosing a sheet shows the preview.

**As Workbook**, a button next to *As Table* on the Data page. It asks for a file name, writes the records with a bold first row, and opens the file in a
window of its own. Through `SafeFile`, as every file. More than 1,048,575 records or 16,384 fields is refused. It takes the records that are loaded, so
those of any source, not only of a query.

## Choices of Claude

- The workbook is saved first and then opened, instead of opening as a new one without a name. That needs no temporary file with data of the user that
  somebody has to clean up, and a later crash loses nothing.
- One package more (DevExpress.Document.Processor), of the licence that is there already. A `SpreadsheetControl` without a window would do without it, but it
  belongs to the thread of the window, which would stand still.

## Not in it

- A range within a sheet, or a table by its name: the whole sheet counts. A sheet with two tables next to each other gives odd records.
- Changes in the file: read again by choosing the source again, as with the others.
- Workbooks with a password.

## Tests

- Reading: names from the first row and without; empty rows; a sheet that does not start in A1; number, date, time, error, leading zeros, yes or no; a formula;
  a cell with only a colour; the three formats; while another program has the file open; a sheet that is gone; a password; no workbook.
- The settings keep the sheet. The window: choosing a file fills the list; going to another source clears it.
- As Workbook: there and back gives the same records; text with `=` in front; the file opens in a window of its own (by hand).
- By hand: the window in two skins, a mail merge and a chart from a sheet.
