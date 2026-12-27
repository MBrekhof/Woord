using System.ComponentModel;
using DevExpress.XtraRichEdit;
using DevExpress.XtraRichEdit.API.Native;
using Shape = DevExpress.XtraRichEdit.API.Native.Shape;

namespace Woord.Ai;

/// <summary>The charts. What these tools answer never holds a value of the CSV or database: it goes to the provider of the model.</summary>
public sealed partial class DocumentTools
{
    const string TypeHelp = "column, bar, line, area, pie, doughnut or scatter. An area in front hides what is behind it, so for several series rather a line.";
    const string AfterHelp = "Exact text from the paragraph to put the chart after. Leave out for the place of the cursor.";
    const string TableHelp = "A Markdown table: the names of the series in the first row, the labels in the first column. Numbers with a decimal point, without thousands separator or unit; an empty cell is no value.";

    /// <summary>The charts of the text itself in the order of their place, without those that tracked changes have removed.</summary>
    List<Shape> Charts()
    {
        var deleted = Deleted(editor.Document);
        return [.. editor.Document.Shapes.Where(s => s.Type == ShapeType.Chart).Select(s => (Shape: s, At: s.Range.Start.ToInt()))
            .Where(s => !deleted.Any(d => d.Start.ToInt() <= s.At && d.End.ToInt() > s.At)).OrderBy(s => s.At).Select(s => s.Shape)];
    }

    /// <summary>How the charts in a range show in what the model reads.</summary>
    static string Marks(List<Shape> charts, DocumentRange range)
    {
        static string Describe(Shape chart)
        {
            try { return WordChart.Describe(chart); }
            catch (Exception) { return "unreadable"; } // the message could quote the data
        }
        var (start, end) = (range.Start.ToInt(), range.End.ToInt());
        return string.Join(" ", charts.Select((c, i) => (Chart: c, Number: i + 1, At: c.Range.Start.ToInt())).Where(c => c.At >= start && c.At < end).Select(c => $"[chart {c.Number}: {Describe(c.Chart)}]"));
    }

    string InsertChart(
        [Description(TypeHelp)] string type,
        [Description("Title above the chart, in the language of the document")] string title,
        [Description(TableHelp)] string data,
        [Description(AfterHelp)] string after = "",
        [Description("Put it at the end of the document")] bool at_end = false) => Chart(() =>
        $"Inserted as chart {Insert(Kind(type), title, ChartNumbers.FromTable(data), after, at_end)}. Tell the user which numbers you used, so that they can check them.");

    string InsertDataChart(
        [Description(TypeHelp)] string type,
        [Description("Title above the chart, in the language of the document")] string title,
        [Description("Column whose values become the groups. For a scatter: the column for the horizontal axis.")] string group_by,
        [Description("What to calculate per group: sum, count (of rows), average, or none to show every row by itself")] string calculation,
        [Description("The columns with the numbers, one per line. Each becomes a series. Empty for count.")] string values = "",
        [Description("Show only this many groups, the largest first. 0 for all.")] int top = 0,
        [Description(AfterHelp)] string after = "",
        [Description("Put it at the end of the document")] bool at_end = false,
        [Description("Number of an existing chart that gets these numbers and stays where it is. 0 for a new chart.")] int instead_of = 0) => Chart(() =>
    {
        var table = records() ?? throw new ChartException("No data has been chosen. The user can do that on the Mail Merge page, under Select Data.");
        var kind = Kind(type);
        var numbers = ChartNumbers.FromRecords(table, group_by, calculation, Lines(values), top, kind == ChartKind.Scatter, out var report);
        if (instead_of == 0) return $"Inserted as chart {Insert(kind, title, numbers, after, at_end)}: {report}";
        numbers.Check(kind);
        Edit(instead_of, shape =>
        {
            WordChart.ChangeKind(shape, kind);
            WordChart.Fill(shape, numbers);
            WordChart.SetTitle(shape, title);
        });
        return $"Changed chart {instead_of}: {report}";
    });

    string ChangeChart(
        [Description("Number of the chart, as read_document and read_selection show it")] int chart,
        [Description("New type, or empty to keep it: " + TypeHelp)] string type = "",
        [Description("New title, or empty to keep it")] string title = "",
        [Description("Names of groups or series to take out, one per line")] string leave_out = "",
        [Description("Names of groups or series to keep, one per line; the others go")] string keep = "",
        [Description("All new numbers, or empty to keep them. " + TableHelp)] string data = "") => Chart(() =>
    {
        var (kind, numbers) = (type.Length == 0 ? (ChartKind?)null : Kind(type), string.IsNullOrWhiteSpace(data) ? null : ChartNumbers.FromTable(data));
        var (gone, kept) = (Lines(leave_out), Lines(keep));
        if (kind == null && numbers == null && gone.Length + kept.Length == 0 && string.IsNullOrWhiteSpace(title)) throw new ChartException("Nothing was asked to change.");
        Edit(chart, shape =>
        {
            if (numbers != null)
            {
                if (kind != null) WordChart.ChangeKind(shape, kind.Value);
                WordChart.Fill(shape, numbers);
            }
            if (gone.Length + kept.Length > 0) WordChart.LeaveOut(shape, gone, kept);
            if (kind != null && numbers == null)
            {
                if (kind == ChartKind.Scatter) WordChart.MakeLabelsNumbers(shape); // before, because the type looks at them
                WordChart.ChangeKind(shape, kind.Value);
            }
            // Only what a chart of this type cannot show: how many groups there are was the choice of whoever made it.
            if (kind is ChartKind.Pie or ChartKind.Doughnut or ChartKind.Scatter || gone.Length + kept.Length > 0) WordChart.Read(shape).Check(WordChart.KindOf(shape), limit: false);
            if (!string.IsNullOrWhiteSpace(title)) WordChart.SetTitle(shape, title);
        });
        return $"Changed chart {chart}." + (numbers == null ? "" : " Tell the user which numbers you used, so that they can check them.");
    });

    static string[] Lines(string text) => text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    static ChartKind Kind(string type) => Enum.GetValues<ChartKind>().Cast<ChartKind?>().FirstOrDefault(k => k.ToString()!.Equals(type.Trim(), StringComparison.OrdinalIgnoreCase))
        ?? throw new ChartException("The type has to be column, bar, line, area, pie, doughnut or scatter.");

    /// <summary>The chat passes the message of an exception on to the model, and that of DevExpress or .NET may quote a value.</summary>
    string Chart(Func<string> action)
    {
        if (editor.ReadOnly || !editor.Enabled) return "Error: the document cannot be changed right now.";
        try { return action(); }
        catch (ChartException e) { return $"Error: {e.Message}"; }
        catch (Exception e) { return $"Error: that did not work with this chart ({e.GetType().Name}). The document has not changed."; }
    }

    /// <summary>Puts a new chart in a paragraph of its own, and gives its number.</summary>
    int Insert(ChartKind kind, string title, ChartNumbers numbers, string after, bool atEnd)
    {
        numbers.Check(kind);
        var document = editor.Document;
        Paragraph paragraph;
        if (atEnd || !string.IsNullOrEmpty(after)) paragraph = FindParagraph(after, atEnd, out var problem) ?? throw new ChartException(problem);
        else
        {
            var caret = document.CaretPosition;
            var part = caret.BeginUpdateDocument();
            var inText = part.GetSubDocumentType() == SubDocumentType.Main;
            caret.EndUpdateDocument(part);
            if (!inText) throw new ChartException("The cursor is in a header, footer or text box, where a chart cannot go. Use after or at_end.");
            paragraph = document.Paragraphs.Get(caret);
        }
        // Made in a document of its own, so that nothing is left here when it fails. That gets the theme of this one.
        using var other = new RichEditDocumentServer();
        other.LoadDocument(document.GetOpenXmlBytes(document.CreateRange(paragraph.Range.End.ToInt() - 1, 1)), DocumentFormat.OpenXml);
        var shape = other.Document.Shapes.InsertChart(other.Document.Range.Start, WordChart.New(kind));
        shape.TextWrapping = TextWrappingType.InLineWithText;
        WordChart.Fill(shape, numbers);
        WordChart.SetTitle(shape, title);
        // ponytail: a table cell may be narrower still; Word makes the cell wider then.
        var section = document.GetSection(paragraph.Range.Start);
        var width = section.Columns.GetColumns() is { Count: > 1 } columns ? columns.Min(c => c.Width) : section.Page.Width - section.Margins.Left - section.Margins.Right;
        if (width > 0 && shape.Size.Width > width) shape.Size = new SizeF(width, shape.Size.Height * width / shape.Size.Width);

        var place = 0;
        Change(document, () =>
        {
            if (paragraph.Range.Length > 1) // an empty paragraph is where the chart can go
            {
                var end = paragraph.Range.End.ToInt() - 1;
                document.InsertText(document.CreatePosition(end), "\r\n");
                paragraph = document.Paragraphs.Get(document.CreatePosition(end + 1));
            }
            if (paragraph.IsInList) document.Paragraphs.RemoveNumberingFromParagraph(paragraph);
            if (paragraph.OutlineLevel > 0)
            {
                paragraph.Style = document.ParagraphStyles[0]; // the one that all others come from
                paragraph.OutlineLevel = 0;
            }
            paragraph.LineSpacingType = ParagraphLineSpacing.Single; // a fixed height would cut the chart off
            place = paragraph.Range.Start.ToInt();
            document.InsertDocumentContent(paragraph.Range.Start, shape.Range);
        });
        return Charts().FindIndex(c => c.Range.Start.ToInt() == place) + 1;
    }

    /// <summary>
    /// Changes a copy in a document of its own and puts that in the place of the chart. DevExpress keeps a change to the chart
    /// itself out of Undo and out of Modified, so closing would lose it without a question.
    /// </summary>
    void Edit(int number, Action<Shape> edit)
    {
        var charts = Charts();
        if (number < 1 || number > charts.Count) throw new ChartException(charts.Count == 0 ? "There is no chart in the document." : $"There is no chart {number}; the last one is chart {charts.Count}.");
        var document = editor.Document;
        var old = charts[number - 1].Range;
        using var other = new RichEditDocumentServer();
        other.LoadDocument(document.GetOpenXmlBytes(old), DocumentFormat.OpenXml);
        other.Document.Revisions.AcceptAll(); // who inserted the old one did not make this change
        // The old one stays, crossed out and with what is attached to it, unless it was a tracked insertion itself.
        if (document.TrackChanges.Enabled && !document.Revisions.Get(document).Any(r => r.Type == RevisionType.Inserted && r.Range.Start.ToInt() <= old.Start.ToInt() && r.Range.End.ToInt() >= old.End.ToInt()))
        {
            foreach (var comment in other.Document.Comments.ToList()) other.Document.Comments.Remove(comment);
            foreach (var bookmark in other.Document.Bookmarks.ToList()) other.Document.Bookmarks.Remove(bookmark);
        }
        var copy = other.Document.Shapes.First(s => s.Type == ShapeType.Chart);
        edit(copy);
        Change(document, () =>
        {
            var at = old.Start.ToInt();
            document.InsertDocumentContent(document.CreatePosition(at + 1), copy.Range);
            document.Delete(document.CreateRange(at, 1));
        });
    }
}
