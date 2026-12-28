using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using DevExpress.Spreadsheet;
using DevExpress.XtraSpreadsheet;
using Woord.Sheets;
using DataTable = System.Data.DataTable;

namespace Woord.MailMerge;

/// <summary>Reads records from a sheet, and writes records to a new workbook. Works without a window, so also in the background.</summary>
public static partial class ExcelFile
{
    public const int MaxRecords = 1_048_575, MaxFields = 16_384; // the first row has the names
    const int MaxText = 32_767;

    /// <summary>The sheets that the user sees.</summary>
    public static List<string> Sheets(string path)
    {
        using var book = Open(path);
        return [.. book.Worksheets.Where(s => s.Visible).Select(s => s.Name)];
    }

    static Workbook Open(string path)
    {
        if (!SheetForm.IsSheet(path)) throw new InvalidDataException($"{Path.GetFileName(path)} is not an Excel file."); // DevExpress would read a CSV, its own way
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); // Excel may have it open
        var book = new Workbook();
        try
        {
            Exception? wrong = null;
            book.InvalidFormatException += (_, e) => wrong = e.Exception;
            var password = false;
            book.EncryptedFilePasswordRequest += (_, _) => password = true;
            try { if (book.LoadDocument(stream) && wrong == null) return book; }
            catch (SpreadsheetUnsupportedFormatException e) { wrong = e; }
            throw new InvalidDataException(password ? $"{Path.GetFileName(path)} has a password. Woord cannot read records from it." : $"{Path.GetFileName(path)} is not an Excel file, or it is damaged.", wrong);
        }
        catch
        {
            book.Dispose();
            throw;
        }
    }

    // ---------------------------------------------------------------- reading

    /// <param name="sheet">Empty: the first one that the user sees.</param>
    public static DataTable Read(string path, string sheet, bool hasHeader, int limit, CancellationToken cancellation)
    {
        using var book = Open(path);
        cancellation.ThrowIfCancellationRequested();
        var from = sheet.Length == 0
            ? book.Worksheets.FirstOrDefault(s => s.Visible) ?? throw new InvalidDataException("There is no sheet with cells in this file.")
            : book.Worksheets.FirstOrDefault(s => s.Name.Equals(sheet, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidDataException($"There is no sheet {sheet} in this file any more.");
        var range = from.GetDataRange();
        // Other programs save a formula without its result. Excel does not, and its results stay as they are.
        if (range.ExistingCells.Any(c => c.HasFormula && c.Value.IsEmpty))
        {
            book.Calculate();
            range = from.GetDataRange(); // one formula can fill more cells
        }

        var merged = Merged(range);
        var table = new DataTable();
        for (var c = 0; c < range.ColumnCount && !hasHeader; c++) MergeSource.AddColumn(table, "", typeof(object));
        // Only the cells that exist: with one far away, the range can have billions.
        foreach (var row in Rows(range))
        {
            cancellation.ThrowIfCancellationRequested();
            if (table.Rows.Count >= limit) break;
            if (row.All(c => IsBlank(c.Value))) continue;
            var others = merged[row[0].RowIndex];
            if (table.Columns.Count == 0)
            {
                var names = new string[range.ColumnCount];
                foreach (var cell in row) names[cell.ColumnIndex - range.LeftColumnIndex] = cell.DisplayText;
                foreach (var (column, first) in others) names[column] = first.DisplayText;
                foreach (var name in names) MergeSource.AddColumn(table, name ?? "", typeof(object));
                continue;
            }
            var record = table.NewRow();
            foreach (var cell in row) record[cell.ColumnIndex - range.LeftColumnIndex] = Read(cell);
            foreach (var (column, first) in others.Where(o => o.First.RowIndex < row[0].RowIndex)) record[column] = Read(first);
            table.Rows.Add(record);
        }
        return table;
    }

    static IEnumerable<List<Cell>> Rows(CellRange range)
    {
        var row = new List<Cell>();
        foreach (var cell in range.ExistingCells)
        {
            if (row.Count > 0 && row[0].RowIndex != cell.RowIndex)
            {
                yield return row;
                row = [];
            }
            row.Add(cell);
        }
        if (row.Count > 0) yield return row;
    }

    /// <summary>
    /// The empty cells under and next to the first one of merged cells, by row. Every record below gets its value, as with a region that is
    /// merged over its towns. Next to it only the names of the columns do.
    /// </summary>
    static ILookup<int, (int Column, Cell First)> Merged(CellRange range)
    {
        var cells = new List<(int Row, int Column, Cell First)>();
        foreach (var merge in range.GetMergedRanges())
        {
            var (first, left) = (merge[0, 0], merge.LeftColumnIndex - range.LeftColumnIndex);
            for (var r = merge.TopRowIndex + 1; r <= Math.Min(merge.BottomRowIndex, range.BottomRowIndex); r++) cells.Add((r, left, first));
            for (var c = 1; c < merge.ColumnCount && left + c < range.ColumnCount; c++) cells.Add((merge.TopRowIndex, left + c, first));
        }
        return cells.ToLookup(c => c.Row, c => (c.Column, c.First));
    }

    static bool IsBlank(CellValue value) => value.IsEmpty || value.IsText && string.IsNullOrWhiteSpace(value.TextValue);

    /// <summary>Numbers and dates as they are, for charts. As Excel shows it: what would lose its meaning, such as 7 for the code 0007.</summary>
    static object Read(Cell cell)
    {
        var value = cell.Value;
        if (value.IsEmpty) return DBNull.Value;
        if (value.IsText) return value.TextValue;
        if (value.IsBoolean) return value.BooleanValue;
        if (value.IsError) return cell.DisplayText;
        // Quoted text, a colour or language and the format for negative numbers do not count.
        var format = Decoration().Replace(cell.NumberFormat, "").Split(';')[0];
        if (value.IsDateTime) return value.NumericValue < 1 || Time().IsMatch(format) ? cell.DisplayText : value.DateTimeValue;
        return Code().IsMatch(format) ? cell.DisplayText : value.NumericValue;
    }

    [GeneratedRegex(@"""[^""]*""|\\.|_.|\*.|\[(?!(?:h+|m+|s+)\])[^\]]*\]", RegexOptions.IgnoreCase)] private static partial Regex Decoration();
    /// <summary>Hours or minutes without a day or a year.</summary>
    [GeneratedRegex(@"^(?=.*[hs\[])[^dy]*$", RegexOptions.IgnoreCase)] private static partial Regex Time();
    /// <summary>Zeros in front, or digits in groups with a dash, as a postal code or a phone number.</summary>
    [GeneratedRegex(@"^(?=.*(00|0#|[0#]-[0#]))[0#() /-]+$")] private static partial Regex Code();

    // ---------------------------------------------------------------- writing

    /// <summary>A new workbook with the names in a bold first row.</summary>
    public static void Write(DataTable records, Stream stream, CancellationToken cancellation = default)
    {
        if (records.Rows.Count > MaxRecords) throw new InvalidDataException($"This data has {records.Rows.Count} records, and a sheet has room for {MaxRecords}.");
        if (records.Columns.Count > MaxFields) throw new InvalidDataException($"This data has {records.Columns.Count} fields, and a sheet has at most {MaxFields} columns.");
        // DevExpress leaves out or changes what a cell cannot hold, without a word.
        var cells = new DataTable();
        foreach (DataColumn column in records.Columns) cells.Columns.Add("", typeof(object));
        cells.Rows.Add([.. records.Columns.Cast<DataColumn>().Select(c => Write(c.ColumnName, c))]);
        var (moments, others) = (new List<(int Row, int Column)>(), new HashSet<int>());
        foreach (DataRow record in records.Rows)
        {
            cancellation.ThrowIfCancellationRequested();
            var row = cells.NewRow();
            for (var c = 0; c < cells.Columns.Count; c++)
            {
                row[c] = Write(record[c], records.Columns[c]);
                if (row[c] is DateTime moment && moment.TimeOfDay != default) moments.Add((cells.Rows.Count, c));
                else if (row[c] is not DBNull) others.Add(c);
            }
            cells.Rows.Add(row);
        }

        using var book = new Workbook();
        var sheet = book.Worksheets[0];
        sheet.Import(cells, false, 0, 0);
        cancellation.ThrowIfCancellationRequested();
        const string Moment = "m/d/yyyy h:mm"; // Excel shows this one as Windows is set
        foreach (var column in moments.GroupBy(m => m.Column))
            if (!others.Contains(column.Key)) sheet.Range.FromLTRB(column.Key, 1, column.Key, records.Rows.Count).NumberFormat = Moment;
            else foreach (var (row, c) in column) sheet.Cells[row, c].NumberFormat = Moment; // a number in the same column would become a date
        sheet.Range.FromLTRB(0, 0, Math.Max(0, cells.Columns.Count - 1), 0).Font.Bold = true;
        // A date that does not fit shows as ####. The first records will do: all of them takes long.
        if (cells.Columns.Count > 0) sheet.Range.FromLTRB(0, 0, cells.Columns.Count - 1, Math.Min(records.Rows.Count, 200)).AutoFitColumns();
        for (var c = 0; c < cells.Columns.Count; c++)
            if (sheet.Columns[c].WidthInCharacters > 60) sheet.Columns[c].WidthInCharacters = 60; // a long text
        book.SaveDocument(stream, DocumentFormat.Xlsx);
        cancellation.ThrowIfCancellationRequested(); // before this replaces a file
    }

    static object Write(object value, DataColumn column)
    {
        var culture = CultureInfo.CurrentCulture;
        object cell = value switch
        {
            DBNull or byte[] => DBNull.Value,
            string or bool => value,
            DateTime date => date.Year < 1900 ? date.ToString(date.TimeOfDay == default ? "d" : "g", culture) : date,
            float number => double.Parse(number.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture), // or 0.1 becomes 0.100000001490116
            double number => number,
            decimal or long or ulong => Exact(Convert.ToDecimal(value)),
            sbyte or byte or short or ushort or int or uint => Convert.ToDouble(value),
            _ => Convert.ToString(value, culture) ?? ""
        };
        if (cell is double wrong && !double.IsFinite(wrong)) return wrong.ToString(culture);
        if (cell is not string text) return cell;
        if (text.Length > MaxText) throw new InvalidDataException($"{column.ColumnName} has a text of {text.Length} characters, and a cell has room for {MaxText}.");
        return text.StartsWith('\'') ? "'" + text : text; // the first one means that text follows, and goes

        // A cell keeps 15 digits; a longer number is one of an invoice or an account.
        object Exact(decimal number) => Math.Abs(number) < 1e28m && (decimal)(double)number == number ? (double)number : number.ToString(culture);
    }
}
