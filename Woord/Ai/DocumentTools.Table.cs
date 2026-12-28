using System.Data;
using System.Globalization;
using DevExpress.XtraRichEdit;
using DevExpress.XtraRichEdit.API.Native;
using DevExpress.XtraRichEdit.Commands;

namespace Woord.Ai;

public sealed partial class DocumentTools
{
    internal const int MaxTableRows = 1000, MaxTableColumns = 63; // a second per thousand rows; and what Word can open

    static (int Rows, List<List<object>> Columns) Cells(DataTable data, int maxRows)
    {
        var rows = data.Rows.Cast<DataRow>().Take(maxRows).ToList();
        return (rows.Count, data.Columns.Cast<DataColumn>().Select(c => rows.Select(r => r[c]).ToList()).ToList());
    }

    /// <summary>
    /// Puts the first records in a table, after the paragraph of the cursor. Not a tool of the chat. False when the editor allows no table there.
    /// </summary>
    public bool InsertTable(DataTable data, int maxRows)
    {
        // Document.Tables itself looks at nothing, not even at a protected document.
        if (!editor.Enabled || !editor.CreateCommand(RichEditCommandId.InsertTable).CanExecute()) return false;
        var (rows, columns) = Cells(data, maxRows);
        var caret = editor.Document.CaretPosition;
        var part = caret.BeginUpdateDocument();
        // A selected paragraph ends where the next one starts, and that can be a cell of a table.
        var selected = editor.Document.Selection;
        var place = selected.Length > 0 && selected.End.ToInt() == caret.ToInt() ? part.CreatePosition(caret.ToInt() - 1) : caret;
        try
        {
            Change(part, () => Fill(part, NewTable(part, place, rows + 1, columns.Count), data, columns));
        }
        finally { caret.EndUpdateDocument(part); }
        editor.ScrollToCaret();
        return true;
    }

    Table NewTable(SubDocument part, DocumentPosition caret, int rows, int columns)
    {
        var place = OwnParagraph(part.Paragraphs.Get(caret), part).Range.Start;
        int Level(int position) => part.Tables.GetTableCell(part.CreatePosition(position))?.Table.NestingLevel ?? -1;
        var at = place.ToInt();
        // Right after a table DevExpress makes one table of the two, and gives back the old one.
        if (at > part.Range.Start.ToInt() && Level(at - 1) > Level(at))
        {
            part.InsertText(place, "\r\n");
            place = part.CreatePosition(at + 1);
        }
        return part.Tables.Create(place, rows, columns, AutoFitBehaviorType.AutoFitToWindow);
    }

    static void Fill(SubDocument part, Table table, DataTable data, List<List<object>> columns)
    {
        table.BeginUpdate(); // or 100 rows already take 8 seconds
        try
        {
            for (var c = 0; c < columns.Count; c++)
            {
                var (cells, format, numbers) = (columns[c], ChartNumbers.DateFormat(columns[c]), IsNumbers(columns[c]));
                part.InsertText(table[0, c].Range.Start, data.Columns[c].ColumnName);
                for (var r = 0; r < cells.Count; r++)
                    part.InsertText(table[r + 1, c].Range.Start, cells[r] is DateTime date ? date.ToString(format) : Convert.ToString(cells[r], CultureInfo.CurrentCulture) ?? "");
                if (!numbers) continue;
                for (var r = 0; r <= cells.Count; r++) part.Paragraphs.Get(table[r, c].Range.Start).Alignment = ParagraphAlignment.Right;
            }
            table.FirstRow.RepeatAsHeaderRow = true;
            var header = part.BeginUpdateCharacters(table.FirstRow.Range);
            header.Bold = true;
            part.EndUpdateCharacters(header);
        }
        finally { table.EndUpdate(); } // or the editor stops painting
    }

    /// <summary>All of it numbers, also as text from a CSV. Not codes such as 00123.</summary>
    static bool IsNumbers(List<object> cells) =>
        ChartNumbers.ReadColumn(cells, out _, out _) is { } numbers && numbers.Any(n => n != null) && !cells.Any(c => c is string text && text.Trim() is ['0', >= '0' and <= '9', ..]);
}
