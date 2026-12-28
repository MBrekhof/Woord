using System.Data;
using System.IO.Compression;
using System.Text;
using DevExpress.Office.Services;
using DevExpress.Spreadsheet;
using DevExpress.XtraRichEdit;
using DevExpress.XtraRichEdit.API.Native;
using DevExpress.XtraSpreadsheet.Services;
using Chart = DevExpress.Spreadsheet.Charts.ChartObject;
using DocumentFormat = DevExpress.XtraRichEdit.DocumentFormat;
using Shape = DevExpress.XtraRichEdit.API.Native.Shape;
using ShapeType = DevExpress.XtraRichEdit.API.Native.ShapeType;

namespace Woord.Tests;

/// <summary>The charts of the chat, through the tools as the model calls them.</summary>
public class ChartToolsTests
{
    const string Quarters = "| | 2025 | 2026 |\n|---|---|---|\n| Q1 | 10 | 14 |\n| Q2 | 12.5 | 11 |\n| Q3 | 9 | 17 |";

    static ChartToolsTests() => OfficeCharts.Instance.ActivateWinFormsCharts();

    static void With(string text, Func<RichEditControl, Func<string, object?, string>, Task> test, DataTable? records = null) => DocumentToolsTests.With(text, test, records);

    static Shape[] Charts(IRichEditDocumentServer editor) => [.. editor.Document.Shapes.Where(s => s.Type == ShapeType.Chart).OrderBy(s => s.Range.Start.ToInt())];

    static Chart Of(Shape shape) => (Chart)shape.ChartFormat.Chart;

    /// <summary>What a chart shows: type, title, and per series its name, labels and values.</summary>
    static string Show(Shape shape)
    {
        static string Cells(DevExpress.Spreadsheet.Charts.ChartData data) => string.Join(",", data.RangeValue.Select(c => c.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        return $"{Of(shape).ChartType} '{(Of(shape).Title.Visible ? Of(shape).Title.PlainText : "")}' " + string.Join(" ", Of(shape).Series.Select(s => $"{s.SeriesName.PlainText}[{Cells(s.Arguments)}:{Cells(s.Values)}]"));
    }

    static string Show(IRichEditDocumentServer editor) => string.Join(" + ", Charts(editor).Select(Show));

    static string Read(Func<string, object?, string> call) => call("read_document", null).ReplaceLineEndings("|").TrimEnd('|');

    /// <summary>One undo takes it back, one redo does it again, and closing would ask to save.</summary>
    static void IsOneStep(RichEditControl editor, string before)
    {
        var after = Show(editor);
        Assert.NotEqual(before, after);
        Assert.True(editor.Modified);
        editor.Undo();
        Assert.Equal(before, Show(editor));
        Assert.False(editor.CanUndo);
        editor.Redo();
        Assert.Equal(after, Show(editor));
    }

    static void Start(RichEditControl editor, Func<string, object?, string> call, string type = "column", string data = Quarters)
    {
        Assert.StartsWith("Inserted as chart", call("insert_chart", new { type, title = "Revenue", data, at_end = true }));
        editor.ClearUndo();
        editor.Modified = false;
    }

    [Fact]
    public void Columns_start_at_0_and_a_line_does_not_have_to() => With("", async (editor, call) =>
    {
        string Start()
        {
            editor.LoadDocument(editor.SaveDocument(DocumentFormat.OpenXml), DocumentFormat.OpenXml); // what Word gets as well
            var scale = Of(Charts(editor)[0]).PrimaryAxes.Last(a => a.AxisType == DevExpress.Spreadsheet.Charts.AxisType.Value).Scaling;
            return scale.AutoMin ? "auto" : $"{scale.Min}";
        }
        const string close = "| | a |\n|---|---|\n| North | 23273 |\n| South | 19821 |", loss = "| | a |\n|---|---|\n| North | 23273 |\n| South | -5 |";
        call("insert_chart", new { type = "column", title = "Sales", data = close, at_end = true });
        Assert.Equal("0", Start());
        foreach (var (type, start) in new[] { ("line", "auto"), ("bar", "0"), ("area", "0"), ("line", "auto"), ("column", "0") })
        {
            Assert.StartsWith("Changed", call("change_chart", new { chart = 1, type }));
            Assert.Equal((type, start), (type, Start()));
        }
        foreach (var (data, start) in new[] { (loss, "auto"), (close, "0") })
        {
            Assert.StartsWith("Changed", call("change_chart", new { chart = 1, data }));
            Assert.Equal(start, Start());
        }
        call("change_chart", new { chart = 1, data = loss });
        Assert.StartsWith("Changed", call("change_chart", new { chart = 1, leave_out = "South" }));
        Assert.Equal("0", Start());
        Assert.StartsWith("Changed", call("change_chart", new { chart = 1, type = "pie" })); // which has no axis
        Assert.StartsWith("Changed", call("change_chart", new { chart = 1, type = "column" }));
        Assert.Equal("0", Start());
    });

    const string Revenue = "ColumnClustered 'Revenue' 2025[Q1,Q2,Q3:10,12.5,9] 2026[Q1,Q2,Q3:14,11,17]";

    [Fact]
    public void Inserts_a_chart_from_a_table() => With("One.\r\nTwo.", async (editor, call) =>
    {
        Assert.StartsWith("Inserted as chart 1. Tell the user which numbers", call("insert_chart", new { type = "column", title = "Revenue", data = Quarters, after = "One" }));
        Assert.Equal(Revenue, Show(editor));
        Assert.Equal("1: One.|2: [chart 1: column, \"Revenue\"]|3: Two.", Read(call));
        Assert.True(Of(Charts(editor)[0]).Legend.Visible);
        Assert.Equal("Revenue", Charts(editor)[0].AltText);
        IsOneStep(editor, "");

        editor.LoadDocument(editor.SaveDocument(DocumentFormat.OpenXml), DocumentFormat.OpenXml);
        Assert.Equal(Revenue, Show(editor));
        Assert.Equal("1: One.|2: [chart 1: column, \"Revenue\"]|3: Two.", Read(call));
    });

    [Theory]
    [InlineData("column")]
    [InlineData("Bar")]
    [InlineData("line")]
    [InlineData("area")]
    [InlineData("pie")]
    [InlineData("doughnut")]
    [InlineData("scatter")]
    public void Every_type_can_be_made_saved_and_changed(string type) => With("", async (editor, call) =>
    {
        const string data = "| | a |\n|---|---|\n| 1.5 | 3 |\n| 4 | 5 |";
        Start(editor, call, type, data);
        editor.LoadDocument(editor.SaveDocument(DocumentFormat.OpenXml), DocumentFormat.OpenXml);
        Assert.EndsWith("'Revenue' a[1.5,4:3,5]", Show(editor));
        Assert.Equal($"1: [chart 1: {type.ToLowerInvariant()}, \"Revenue\"]", Read(call));
        foreach (var other in new[] { "scatter", "line", "pie", "bar", "doughnut", "area", "column", type })
        {
            Assert.Equal("Changed chart 1.", call("change_chart", new { chart = 1, type = other }));
            Assert.EndsWith("'Revenue' a[1.5,4:3,5]", Show(editor));
            Assert.Equal($"1: [chart 1: {other.ToLowerInvariant()}, \"Revenue\"]", Read(call));
        }
        using var pdf = new MemoryStream();
        editor.ExportToPdf(pdf);
    });

    [Fact]
    public void A_scatter_gets_real_numbers_for_its_horizontal_axis() => With("", async (editor, call) =>
    {
        Start(editor, call, "column", "| | a |\n|---|---|\n| 2020 | 3 |\n| 2024 | 5 |");
        call("change_chart", new { chart = 1, type = "scatter" });
        Assert.All(Of(Charts(editor)[0]).Series[0].Arguments.RangeValue, c => Assert.True(c.Value.IsNumeric));
        Assert.Matches(@"<c:xVal><c:numRef>.*?<c:v>2020</c:v>.*?</c:xVal>", Everything(editor.SaveDocument(DocumentFormat.OpenXml)));
        Assert.StartsWith("Error: A scatter chart needs numbers", call("change_chart", new { chart = 1, type = "scatter", data = Quarters }));
    });

    [Fact]
    public void Labels_that_can_be_read_two_ways_do_not_become_numbers() => With("", async (editor, call) =>
    {
        Start(editor, call, "column", "| | a |\n|---|---|\n| 1.234 | 3 |\n| 2.500 | 5 |");
        var before = Show(editor);
        Assert.StartsWith("Error: The labels can be read as numbers in two ways", call("change_chart", new { chart = 1, type = "scatter" }));
        Assert.Equal(before, Show(editor));
        call("change_chart", new { chart = 1, data = "| | a |\n|---|---|\n| 1.234 | 3 |\n| 2.5 | 5 |" });
        call("change_chart", new { chart = 1, type = "scatter" });
        Assert.EndsWith("a[1.234,2.5:3,5]", Show(editor));
    });

    [Theory]
    [InlineData("type", "line", "LineMarker 'Revenue' 2025[Q1,Q2,Q3:10,12.5,9] 2026[Q1,Q2,Q3:14,11,17]")]
    [InlineData("title", "Turnover\nper quarter", "ColumnClustered 'Turnover per quarter' 2025[Q1,Q2,Q3:10,12.5,9] 2026[Q1,Q2,Q3:14,11,17]")]
    [InlineData("leave_out", "q2", "ColumnClustered 'Revenue' 2025[Q1,Q3:10,9] 2026[Q1,Q3:14,17]")]
    [InlineData("leave_out", "2025", "ColumnClustered 'Revenue' 2026[Q1,Q2,Q3:14,11,17]")]
    [InlineData("leave_out", "Q1\n2026\nQ3", "ColumnClustered 'Revenue' 2025[Q2:12.5]")]
    [InlineData("keep", "Q3\nQ1", "ColumnClustered 'Revenue' 2025[Q1,Q3:10,9] 2026[Q1,Q3:14,17]")]
    [InlineData("keep", "2026", "ColumnClustered 'Revenue' 2026[Q1,Q2,Q3:14,11,17]")]
    [InlineData("data", "| | a | b | c |\n|---|---|---|---|\n| x | 1 | | 3 |", "ColumnClustered 'Revenue' a[x:1] b[x:] c[x:3]")]
    public void Changes_a_chart_in_one_step(string what, string value, string expected) => With("One.\r\n", async (editor, call) =>
    {
        Start(editor, call);
        Of(Charts(editor)[0]).Series[^1].Fill.SetSolidFill(System.Drawing.Color.Red);
        Assert.StartsWith("Changed chart 1.", call("change_chart", what switch
        {
            "type" => new { chart = 1, type = value },
            "title" => new { chart = 1, title = value },
            "leave_out" => new { chart = 1, leave_out = value },
            "keep" => new { chart = 1, keep = value },
            _ => (object)new { chart = 1, data = value }
        }));
        Assert.Equal(expected, Show(editor));
        if (value is "2025" or "2026" or "line") Assert.Equal(System.Drawing.Color.Red.ToArgb(), Of(Charts(editor)[0]).Series[^1].Fill.SolidFill.Color.ToArgb());
        IsOneStep(editor, Revenue);
        editor.LoadDocument(editor.SaveDocument(DocumentFormat.OpenXml), DocumentFormat.OpenXml);
        Assert.Equal(expected, Show(editor));
    });

    /// <summary>All text in the docx, also that of the Excel file inside.</summary>
    static string Everything(byte[] docx)
    {
        var text = new StringBuilder();
        void Add(Stream zipped)
        {
            using var zip = new ZipArchive(zipped);
            foreach (var entry in zip.Entries)
            {
                using var content = new MemoryStream();
                using (var from = entry.Open()) from.CopyTo(content);
                content.Position = 0;
                if (entry.Name.EndsWith(".xlsx")) Add(content);
                else text.Append(Encoding.UTF8.GetString(content.ToArray()));
            }
        }
        Add(new MemoryStream(docx));
        return text.ToString();
    }

    [Fact]
    public void What_is_left_out_is_not_in_the_file_either() => With("", async (editor, call) =>
    {
        Start(editor, call, data: "| | Public | Wages |\n|---|---|---|\n| Ann | 1 | 737373 |\n| Zebedee | 919191 | 2 |");
        Assert.Contains("Zebedee", Everything(editor.SaveDocument(DocumentFormat.OpenXml)));
        call("change_chart", new { chart = 1, leave_out = "Zebedee\nWages" });
        Assert.Equal("ColumnClustered 'Revenue' Public[Ann:1]", Show(editor));
        var file = Everything(editor.SaveDocument(DocumentFormat.OpenXml));
        Assert.Contains("Ann", file);
        foreach (var gone in new[] { "Zebedee", "Wages", "737373", "919191" }) Assert.DoesNotContain(gone, file);

        call("change_chart", new { chart = 1, data = "| | New |\n|---|---|\n| Bob | 5 |" });
        Assert.DoesNotContain("Ann", Everything(editor.SaveDocument(DocumentFormat.OpenXml)));
    });

    [Theory]
    [InlineData("leave_out", "Q4", "There is no group or series \"Q4\" in this chart. Ask the user for the exact name.")]
    [InlineData("leave_out", "Q1\nQ2\nQ3", "Nothing would be left in the chart.")]
    [InlineData("keep", "2024", "There is no group or series \"2024\" in this chart. Ask the user for the exact name.")]
    [InlineData("type", "pie", "A pie or doughnut shows one series. Choose one, or take another type.")]
    [InlineData("type", "scatter", "A scatter chart needs numbers in the first column, for the horizontal axis.")]
    [InlineData("type", "radar", "The type has to be column, bar, line, area, pie, doughnut or scatter.")]
    [InlineData("title", "", "Nothing was asked to change.")]
    public void Refuses_a_change_and_leaves_the_chart_alone(string what, string value, string reason) => With("", async (editor, call) =>
    {
        Start(editor, call);
        Assert.Equal($"Error: {reason}", call("change_chart", what switch
        {
            "type" => new { chart = 1, type = value },
            "title" => new { chart = 1, title = value },
            "leave_out" => new { chart = 1, leave_out = value },
            _ => (object)new { chart = 1, keep = value }
        }));
        Assert.Equal(Revenue, Show(editor));
        Assert.False(editor.CanUndo);
        Assert.Equal("Error: There is no chart 2; the last one is chart 1.", call("change_chart", new { chart = 2, type = "line" }));
    });

    [Fact]
    public void Two_things_with_one_name() => With("", async (editor, call) =>
    {
        Start(editor, call, data: "| | North | South |\n|---|---|---|\n| North | 1 | 2 |\n| Other | 3 | 4 |\n| Other | 5 | 6 |");
        Assert.StartsWith("Error: Both a group and a series are called \"North\"", call("change_chart", new { chart = 1, leave_out = "North" }));
        call("change_chart", new { chart = 1, leave_out = "Other" }); // all of them
        Assert.Equal("ColumnClustered 'Revenue' North[North:1] South[North:2]", Show(editor));
    });

    [Fact]
    public void Charts_laid_out_by_someone_else() => With("", async (editor, call) =>
    {
        void Lay(Action<Worksheet, Chart> how)
        {
            editor.CreateNewDocument();
            Start(editor, call);
            var chart = Charts(editor)[0];
            how((Worksheet)chart.ChartFormat.Worksheet, Of(chart));
            editor.LoadDocument(editor.SaveDocument(DocumentFormat.OpenXml), DocumentFormat.OpenXml);
        }
        // The series below each other instead of beside each other, in an Excel table
        Lay((sheet, chart) =>
        {
            sheet.Tables.Add(sheet["A1:C4"], true);
            chart.SelectData(sheet["A1:C4"], DevExpress.Spreadsheet.Charts.ChartDataDirection.Row);
        });
        Assert.Equal("ColumnClustered 'Revenue' Q1[2025,2026:10,14] Q2[2025,2026:12.5,11] Q3[2025,2026:9,17]", Show(editor));
        call("change_chart", new { chart = 1, leave_out = "2025\nQ2" });
        Assert.Equal("ColumnClustered 'Revenue' Q1[2026:14] Q3[2026:17]", Show(editor));

        // What would go wrong without a word
        foreach (var how in new Action<Worksheet, Chart>[]
        {
            (sheet, _) => sheet["C4"].Formula = "=B4*2",
            (sheet, _) => sheet["E9"].Formula = "=SUM(B2:B4)",
            (sheet, chart) => chart.Series[1].Arguments = DevExpress.Spreadsheet.Charts.ChartData.FromRange(sheet["B2:B4"]),
            (sheet, chart) => chart.Series[1].Values = DevExpress.Spreadsheet.Charts.ChartData.FromRange(sheet["C1:C3"]),
            (sheet, _) => sheet.Rows[2].Visible = false,
            (sheet, chart) => chart.Title.SetReference(sheet["A2"])
        })
        {
            Lay(how);
            var before = Show(editor);
            Assert.StartsWith("Error: The data of this chart is laid out in a way", call("change_chart", new { chart = 1, leave_out = "Q3" }));
            Assert.Equal(before, Show(editor));
            Assert.StartsWith("Changed", call("change_chart", new { chart = 1, data = "| | n |\n|---|---|\n| x | 1 |" }));
            Assert.EndsWith("n[x:1]", Show(editor));
        }
    });

    // ---------------------------------------------------------------- place

    [Fact]
    public void Goes_where_it_is_asked() => With("Head\r\nItem\r\n\r\nLast", async (editor, call) =>
    {
        var document = editor.Document;
        call("replace_text", new { find = "Head", replacement = "# Head" });
        call("replace_text", new { find = "Item", replacement = "- Item" });
        document.Paragraphs[3].LineSpacingType = ParagraphLineSpacing.Exactly;
        document.Paragraphs[3].LineSpacing = 40;
        void Insert(object where, string expected)
        {
            editor.ClearUndo();
            Assert.StartsWith("Inserted", call("insert_chart", where));
            Assert.Equal(expected, Read(call));
            var paragraph = document.Paragraphs.Get(Charts(editor)[0].Range.Start);
            Assert.Equal((ParagraphLineSpacing.Single, 0, false), (paragraph.LineSpacingType, paragraph.OutlineLevel, paragraph.IsInList));
            editor.Undo();
            Assert.Equal("1: # Head|2: - Item|4: Last", Read(call));
        }
        const string chart = "[chart 1: line, \"T\"]";
        var (type, title, data) = ("line", "T", Quarters);
        Insert(new { type, title, data, after = "Head" }, $"1: # Head|2: {chart}|3: - Item|5: Last");
        Insert(new { type, title, data, after = "Item" }, $"1: # Head|2: - Item|3: {chart}|5: Last");
        Insert(new { type, title, data, at_end = true }, $"1: # Head|2: - Item|4: Last|5: {chart}");
        document.CaretPosition = document.CreatePosition(2); // halfway a word: that stays whole
        Insert(new { type, title, data }, $"1: # Head|2: {chart}|3: - Item|5: Last");
        document.CaretPosition = document.Paragraphs[2].Range.Start; // the empty one
        Insert(new { type, title, data }, $"1: # Head|2: - Item|3: {chart}|4: Last");
        Assert.Equal("Error: the text to insert after is not in the document.", call("insert_chart", new { type, title, data, after = "Nowhere" }));

        var header = document.Sections[0].BeginUpdateHeader();
        header.AppendText("x");
        document.Sections[0].EndUpdateHeader(header);
        document.ChangeActiveDocument(header);
        Assert.Equal("Error: The cursor is in a header, footer or text box, where a chart cannot go. Use after or at_end.", call("insert_chart", new { type, title, data }));
        document.ChangeActiveDocument(document);
        Assert.Equal("1: # Head|2: - Item|4: Last", Read(call));
    });

    [Fact]
    public void Fits_the_text() => With("One.", async (editor, call) =>
    {
        var section = editor.Document.Sections[0];
        section.Page.Width = section.Margins.Left + section.Margins.Right + 900;
        Start(editor, call);
        var size = Charts(editor)[0].Size;
        Assert.Equal((900, 525), ((int)Math.Round(size.Width), (int)Math.Round(size.Height)));
        var columns = section.Columns.CreateUniformColumns(section.Page, 100, 2);
        foreach (var column in columns) column.Width = 400;
        section.Columns.SetColumns(columns);
        Start(editor, call);
        Assert.Equal(400, (int)Math.Round(Charts(editor)[1].Size.Width));
        // the columns of the ribbon
        new DevExpress.XtraRichEdit.Commands.SetSectionOneColumnCommand(editor).Execute();
        new DevExpress.XtraRichEdit.Commands.SetSectionTwoColumnsCommand(editor).Execute();
        Start(editor, call);
        Assert.Equal((int)Math.Round((900 - section.Columns.GetColumns()[0].Spacing) / 2), (int)Math.Round(Charts(editor)[2].Size.Width));
    });

    [Fact]
    public void In_a_table_and_next_to_a_field() => With("", async (editor, call) =>
    {
        call("insert_text", new { text = "| a | b |\n|---|---|\n| c | d |\n\nEnd {{Name}} here" });
        Assert.StartsWith("Inserted", call("insert_chart", new { type = "line", title = "In a cell", data = Quarters, after = "c" }));
        Assert.StartsWith("Inserted", call("insert_chart", new { type = "line", title = "At the end", data = Quarters, at_end = true }));
        // One in the line itself, right in front of the field
        var field = editor.Document.Fields[0];
        var inline = editor.Document.Shapes.InsertChart(field.Range.Start, DevExpress.XtraRichEdit.API.Native.ChartType.Line);
        inline.TextWrapping = TextWrappingType.InLineWithText;
        var before = editor.Document.Text;
        var paragraphs = editor.Document.Paragraphs.Count;
        for (var chart = 1; chart <= 3; chart++) Assert.StartsWith("Changed", call("change_chart", new { chart, type = "bar", title = $"Chart {chart}", data = Quarters }));
        Assert.Equal(before, editor.Document.Text);
        Assert.Equal((paragraphs, 1, 1), (editor.Document.Paragraphs.Count, editor.Document.Fields.Count, editor.Document.Tables.Count));
        Assert.Equal(["Chart 1", "Chart 2", "Chart 3"], Charts(editor).Select(c => Of(c).Title.PlainText));
        Assert.NotNull(editor.Document.Tables.GetTableCell(Charts(editor)[0].Range.Start));
    });

    [Fact]
    public void A_floating_chart_stays_where_it_is() => With("One two three.\r\nNext", async (editor, call) =>
    {
        var shape = editor.Document.Shapes.InsertChart(editor.Document.CreatePosition(4), DevExpress.XtraRichEdit.API.Native.ChartType.ColumnClustered);
        (shape.TextWrapping, shape.Offset) = (TextWrappingType.Square, new PointF(300, 200));
        call("change_chart", new { chart = 1, type = "bar", title = "Moved?", data = Quarters });
        shape = Assert.Single(Charts(editor));
        Assert.Equal((4, TextWrappingType.Square, new PointF(300, 200)), (shape.Range.Start.ToInt(), shape.TextWrapping, shape.Offset));
        editor.Document.Selection = shape.Range;
        Assert.Equal("[chart 1: bar, \"Moved?\"]", call("read_selection", null));
    });

    // ---------------------------------------------------------------- which chart

    [Fact]
    public void Counts_the_charts_that_are_there() => With("One.\r\nTwo.", async (editor, call) =>
    {
        foreach (var (title, after) in new[] { ("B", "Two"), ("A", "One") }) call("insert_chart", new { type = "line", title, data = Quarters, after });
        Assert.Equal("1: One.|2: [chart 1: line, \"A\"]|3: Two.|4: [chart 2: line, \"B\"]", Read(call));
        editor.Document.TrackChanges.Enabled = true;
        var first = Charts(editor)[0];
        var comment = editor.Document.Comments.Create(Charts(editor)[1].Range, "Me");
        call("change_chart", new { chart = 2, title = "B2" });
        Assert.Equal(3, Charts(editor).Length); // the old one is crossed out
        Assert.Single(editor.Document.Comments);
        Assert.Equal("1: One.|2: [chart 1: line, \"A\"]|3: Two.|4: [chart 2: line, \"B2\"]", Read(call));
        editor.Document.Delete(first.Range);
        Assert.Equal("1: One.|3: Two.|4: [chart 1: line, \"B2\"]", Read(call));
        call("change_chart", new { chart = 1, type = "bar" });
        editor.Document.Revisions.AcceptAll();
        Assert.StartsWith("BarClustered 'B2'", Show(editor));
        Assert.Single(Charts(editor));
    });

    [Fact]
    public void A_comment_on_a_chart_that_is_a_tracked_insertion_stays() => With("One.", async (editor, call) =>
    {
        editor.Document.TrackChanges.Enabled = true;
        Start(editor, call);
        editor.Document.Comments.Create(Charts(editor)[0].Range, "Me");
        call("change_chart", new { chart = 1, type = "line" });
        Assert.StartsWith("LineMarker", Show(editor)); // one chart: what was only just inserted is replaced
        Assert.Equal("Me", Assert.Single(editor.Document.Comments).Author);
        editor.Document.TrackChanges.Enabled = false;
        call("change_chart", new { chart = 1, type = "bar" });
        Assert.DoesNotContain(editor.Document.Revisions, r => r.Range.Contains(Charts(editor)[0].Range.Start));
    });

    [Fact]
    public void With_the_merged_data_showing() => With("Dear ", async (editor, call) =>
    {
        editor.Document.Fields.Create(editor.Document.Range.End, "MERGEFIELD Person");
        editor.Document.AppendText(",\r\nHere it is:\r\nEnd");
        (editor.Options.MailMerge.DataSource, editor.Options.MailMerge.ViewMergedData) = (Salaries(), true);
        Assert.StartsWith("Inserted", call("insert_data_chart", new { type = "bar", title = "T", group_by = "Town", calculation = "count", after = "Here it is" }));
        Assert.EndsWith("2: Here it is:|3: [chart 1: bar, \"T\"]|4: End", Read(call));
        editor.Options.MailMerge.ActiveRecord = 1;
        call("change_chart", new { chart = 1, title = "U" });
        Assert.Equal("1: Dear Bartholomew,|2: Here it is:|3: [chart 1: bar, \"U\"]|4: End", Read(call));
        editor.Undo();
        Assert.EndsWith("3: [chart 1: bar, \"T\"]|4: End", Read(call));
    }, Salaries());

    [Fact]
    public void A_comment_on_the_chart_stays() => With("One.", async (editor, call) =>
    {
        Start(editor, call);
        editor.Document.Comments.Create(Charts(editor)[0].Range, "Me");
        call("change_chart", new { chart = 1, type = "line" });
        Assert.Equal("Me", Assert.Single(editor.Document.Comments).Author);
    });

    [Fact]
    public void Leaves_a_read_only_document_alone() => With("One.", async (editor, call) =>
    {
        Start(editor, call);
        editor.ReadOnly = true;
        Assert.Equal("Error: the document cannot be changed right now.", call("change_chart", new { chart = 1, type = "line" }));
        Assert.Equal("Error: the document cannot be changed right now.", call("insert_chart", new { type = "line", title = "x", data = Quarters }));
        Assert.Equal(Revenue, Show(editor));
    });

    [Fact]
    public void A_title_is_text_and_not_markup() => With("", async (editor, call) =>
    {
        call("insert_chart", new { type = "line", title = "a <b>b</b> x<5 & y>3 <image=\\\\server\\share>", data = Quarters });
        Assert.Equal("a < b>b< /b> x<5 & y>3 < image=\\\\server\\share>", Of(Charts(editor)[0]).Title.PlainText);
        using var pdf = new MemoryStream();
        editor.ExportToPdf(pdf);
        using var read = new RichEditDocumentServer();
        read.LoadDocument(Pdf.PdfToDocumentConverter.Convert(pdf).Docx, DocumentFormat.OpenXml);
        Assert.Contains("< b>b< /b>", read.Text);
    });

    // ---------------------------------------------------------------- the CSV or database

    static DataTable Salaries()
    {
        var table = new DataTable();
        foreach (var name in new[] { "Person", "Town", "Salary", "Remark" }) table.Columns.Add(name, typeof(object));
        table.Rows.Add("Aldegonde", "Xanten", 7001, "<image=x>");
        table.Rows.Add("Bartholomew", "Yerseke", 7002, "strictly private");
        table.Rows.Add("Cunegonde", "Xanten", 7003, "=SUM(A1)");
        table.Rows.Add("Desiderius", null, 7004, null);
        return table;
    }

    /// <summary>The rows stay on this computer: nothing that a tool answers, now or when it reads the chart back, holds a value.</summary>
    [Fact]
    public void No_answer_holds_a_value_of_the_data() => With("Report", async (editor, call) =>
    {
        var answers = new List<string>();
        string Ask(string tool, object? arguments)
        {
            var answer = call(tool, arguments);
            answers.Add(answer);
            return answer;
        }
        var (type, title) = ("column", "Salaries");
        Assert.Equal("Inserted as chart 1: 3 groups from 4 rows.", Ask("insert_data_chart", new { type, title, group_by = "Town", calculation = "sum", values = "Salary", at_end = true }));
        Assert.Equal("ColumnClustered 'Salaries' Salary[Xanten,Yerseke,-:14004,7002,7004]", Show(editor));
        Assert.Equal("Changed chart 1: The 2 largest of 4 points from 4 rows.", Ask("insert_data_chart", new { type = "pie", title = "Top", group_by = "Person", calculation = "none", values = "Salary", top = 2, instead_of = 1 }));
        Assert.Equal("Pie 'Top' Salary[Desiderius,Cunegonde:7004,7003]", Show(editor));
        Assert.Equal("Inserted as chart 1: 4 groups from 4 rows.", Ask("insert_data_chart", new { type, title, group_by = "Remark", calculation = "count", after = "Report" }));
        Assert.Contains("<image=x>,strictly private,=SUM(A1),-", Show(editor));

        Assert.Equal("Error: 3 of 3 values in Remark are not numbers.", Ask("insert_data_chart", new { type, title, group_by = "Town", calculation = "sum", values = "Remark" }));
        Assert.StartsWith("Error: 3 of 3", Ask("insert_data_chart", new { type = "scatter", title, group_by = "Town", calculation = "none", values = "Salary" })[..("Error: 3 of 3".Length)]);
        Assert.StartsWith("Error: There is no column", Ask("insert_data_chart", new { type, title, group_by = "Nope", calculation = "sum", values = "Salary" }));
        Assert.StartsWith("Error: There is no group", Ask("change_chart", new { chart = 1, leave_out = "Nobody" }));
        Assert.StartsWith("Error: A scatter", Ask("change_chart", new { chart = 1, type = "scatter" }));
        Assert.Equal("Changed chart 2.", Ask("change_chart", new { chart = 2, type = "bar" }));

        // A title that shows a cell of the data, as Word allows
        var shape = Charts(editor)[1];
        Of(shape).Title.SetReference(((Worksheet)shape.ChartFormat.Worksheet)["A2"]);
        Assert.Contains("[chart 2: bar, no title]", Ask("read_document", null));
        editor.SelectAll();
        Assert.Contains("[chart 2: bar, no title]", Ask("read_selection", null));
        Ask("insert_data_chart", new { type, title = "", group_by = "Person", calculation = "sum", values = "Salary", instead_of = 2 });
        Assert.StartsWith("ColumnClustered ''", Show(Charts(editor)[1])); // no longer the cell
        Ask("read_document", null);
        Ask("list_merge_fields", null);

        foreach (var value in Salaries().Rows.Cast<DataRow>().SelectMany(r => r.ItemArray).Where(v => v is not DBNull).Append(14004))
            Assert.All(answers, a => Assert.DoesNotContain(value!.ToString()!, a));
    }, Salaries());

    [Fact]
    public void Without_data_or_with_too_much() => With("", async (editor, call) =>
    {
        var many = new DataTable();
        many.Columns.Add("Id");
        for (var i = 0; i < 87; i++) many.Rows.Add($"id{i}");
        await Task.CompletedTask;
        With("", async (_, ask) => Assert.StartsWith("Error: 87 groups are too many for a chart; 50 is the most.", ask("insert_data_chart", new { type = "bar", title = "x", group_by = "Id", calculation = "count" })), many);
        With("", async (_, ask) => Assert.StartsWith("Inserted as chart 1: The 10 largest of 87 groups", ask("insert_data_chart", new { type = "bar", title = "x", group_by = "Id", calculation = "count", top = 10 })), many);
    });
}
