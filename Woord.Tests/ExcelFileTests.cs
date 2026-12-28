using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using DevExpress.Spreadsheet;
using DevExpress.XtraEditors;
using Woord.MailMerge;
using DataTable = System.Data.DataTable;

namespace Woord.Tests;

/// <summary>A sheet as a source, and records as a workbook.</summary>
public sealed class ExcelFileTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("woord-excel").FullName;
    readonly CultureInfo culture = CultureInfo.CurrentCulture;

    public ExcelFileTests() => CultureInfo.CurrentCulture = new CultureInfo("nl-NL") { DateTimeFormat = { ShortDatePattern = "d-M-yyyy", ShortTimePattern = "HH:mm" } };

    public void Dispose()
    {
        CultureInfo.CurrentCulture = culture;
        Directory.Delete(folder, recursive: true);
    }

    string Book(Action<IWorkbook> fill, string name = "book.xlsx", DocumentFormat? format = null, string? password = null)
    {
        var path = Path.Combine(folder, name);
        using var book = new Workbook();
        fill(book);
        book.Calculate();
        if (password == null) book.SaveDocument(path, format ?? DocumentFormat.Xlsx);
        else book.SaveDocument(path, DocumentFormat.Xlsx, new EncryptionSettings { Type = EncryptionType.Strong, Password = password });
        return path;
    }

    static DataTable Read(string path, string sheet = "", bool header = true, int limit = int.MaxValue) =>
        new MergeSource { Kind = SourceKind.Excel, FilePath = path, Sheet = sheet, HasHeader = header }.LoadAsync(limit).GetAwaiter().GetResult();

    static string Show(DataTable table) => string.Join("|", table.Rows.Cast<DataRow>().Select(r => string.Join(";", r.ItemArray)).Prepend(string.Join(";", table.Columns.Cast<DataColumn>().Select(c => c.ColumnName))));

    static void Fill(Worksheet sheet, string start, params string[] rows)
    {
        var first = sheet[start][0];
        for (var r = 0; r < rows.Length; r++)
            foreach (var (c, text) in rows[r].Split(';').Index())
                if (text.Length > 0) sheet.Cells[first.RowIndex + r, first.ColumnIndex + c].Value = text;
    }

    // ---------------------------------------------------------------- reading

    [Theory]
    [InlineData("a.xlsx"), InlineData("a.xls"), InlineData("a.xlsb")]
    public void A_sheet_gives_records(string name)
    {
        var path = Book(book =>
        {
            Fill(book.Worksheets[0], "B3", "Name;Town;;Name", "Anna;Breda;x;1", ";;;", "  ;;;", "Bob;;y;2");
            book.Worksheets[0]["Z99"].FillColor = System.Drawing.Color.Red;
        }, name, name.EndsWith("xlsx") ? DocumentFormat.Xlsx : name.EndsWith("xlsb") ? DocumentFormat.Xlsb : DocumentFormat.Xls);
        using var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read); // as Excel does
        Assert.Equal("Name;Town;Column3;Name2|Anna;Breda;x;1|Bob;;y;2", Show(Read(path)));
        Assert.Equal("Column1;Column2;Column3;Column4|Name;Town;;Name", Show(Read(path, header: false, limit: 1)));
        Assert.Equal(1, Read(path, limit: 1).Rows.Count);
    }

    /// <summary>What a mail merge would print, and whether it is still a number or a date for a chart.</summary>
    [Theory]
    [InlineData(1234.5, "#,##0.00", 1234.5)]
    [InlineData(0.15, "0%", 0.15)]
    [InlineData(12.5, "\"€\" #,##0.00;[Red]\"€\" -#,##0.00", 12.5)]
    [InlineData(12.5, "_-€ * #,##0.00_-;_-€ * #,##0.00-_-;_-€ * \"-\"??_-;_-@_-", 12.5)]
    [InlineData(0.5, "0.00", 0.5)]
    [InlineData(0, "0", 0.0)]
    [InlineData(-3, "0;-0", -3.0)]
    [InlineData(7, "General", 7.0)]
    [InlineData(1500, "0.00E+00", 1500.0)]
    [InlineData(7, "0000", "0007")]
    [InlineData(90210, "00000", "90210")]
    [InlineData(612345678, "0000000000", "0612345678")]
    [InlineData(612345678, "00-00000000", "06-12345678")]
    [InlineData(2025551234, "[<=9999999]###-####;(###) ###-####", "(202) 555-1234")]
    [InlineData(612345678, "0# ## ## ## ##", "06 12 34 56 78")]
    [InlineData(612345678, "0#\".\"##\".\"##\".\"##\".\"##", "06.12.34.56.78")]
    [InlineData(1.5, "00.00", 1.5)]
    [InlineData(0.5, "h:mm", "12:00")]
    [InlineData(1.5, "[h]:mm", "36:00")]
    [InlineData(1.5, "h:mm", "12:00")]
    [InlineData(46023, "d-m-yyyy", "date 2026-01-01")]
    [InlineData(46023, "[$-413]dddd d mmmm yyyy;@", "date 2026-01-01")]
    [InlineData(46023, "mmm-yy", "date 2026-01-01")]
    [InlineData(46023.75, "d-m-yyyy h:mm", "date 2026-01-01 18:00")]
    public void Numbers_and_dates_stay_what_they_are_unless_that_loses_something(double value, string format, object expected)
    {
        var path = Book(book =>
        {
            book.Worksheets[0]["A1"].Value = value;
            book.Worksheets[0]["A1"].NumberFormat = format;
        });
        if (expected is string text && text.StartsWith("date ")) expected = DateTime.Parse(text[5..], CultureInfo.InvariantCulture);
        Assert.Equal(expected, Read(path, header: false).Rows[0][0]);
    }

    [Fact]
    public void Other_values()
    {
        var path = Book(book =>
        {
            var sheet = book.Worksheets[0];
            Fill(sheet, "A1", "Yes;Error;Formula;Empty");
            sheet["E1"].Value = 2026;
            sheet["A2"].Value = true;
            sheet["B2"].Formula = "=1/0";
            sheet["C2"].Formula = "=2*21";
            sheet["D2"].Formula = "=\"\"";
            sheet["E2"].Value = "=1+1";
        });
        var table = Read(path);
        Assert.Equal(["Yes", "Error", "Formula", "Empty", "2026"], table.Columns.Cast<DataColumn>().Select(c => c.ColumnName));
        Assert.Equal([true, "#DIV/0!", 42.0, "", "=1+1"], table.Rows[0].ItemArray);
    }

    [Fact]
    public void A_formula_without_a_result_is_calculated()
    {
        var path = Book(book =>
        {
            Fill(book.Worksheets[0], "A1", "Sum");
            book.Worksheets[0]["A2"].Formula = "=2*21";
        });
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Update)) // as most libraries write it
        {
            var entry = zip.Entries.Single(e => e.FullName.EndsWith("sheet1.xml"));
            string xml;
            using (var reader = new StreamReader(entry.Open())) xml = reader.ReadToEnd();
            var without = Regex.Replace(xml, "(</(?:\\w+:)?f>)<(?:\\w+:)?v>42</(?:\\w+:)?v>", "$1");
            Assert.NotEqual(xml, without);
            entry.Delete();
            using var writer = new StreamWriter(zip.CreateEntry(entry.FullName).Open());
            writer.Write(without);
        }
        Assert.Equal(42.0, Read(path).Rows[0][0]);
    }

    [Fact]
    public void Dates_that_count_from_1904()
    {
        var path = Book(book =>
        {
            book.DocumentSettings.Calculation.Use1904DateSystem = true;
            var sheet = book.Worksheets[0];
            foreach (var (cell, value, format) in new[] { ("A1", 44561, "d-m-yyyy"), ("B1", 0.5, "h:mm"), ("C1", -0.25, "h:mm"), ("D1", 1.5, "[h]:mm") }) (sheet[cell].Value, sheet[cell].NumberFormat) = (value, format);
        });
        Assert.Equal([new DateTime(2026, 1, 1), "12:00", "-06:00", "36:00"], Read(path, header: false).Rows[0].ItemArray);
    }

    [Fact]
    public void Merged_cells_count_for_every_record_below()
    {
        var path = Book(book =>
        {
            var sheet = book.Worksheets[0];
            Fill(sheet, "A1", "Region;Address;;Amount", "North;a;b;1", ";c;d;2", ";;;", "South;e;f;", "Closed;;;4");
            foreach (var range in new[] { "A2:A4", "B1:C1", "A6:C6" }) sheet.MergeCells(sheet.Range[range]);
        });
        Assert.Equal("Region;Address;Address2;Amount|North;a;b;1|North;c;d;2|South;e;f;|Closed;;;4", Show(Read(path)));
    }

    [Fact]
    public void Merged_cells_that_do_not_start_in_the_corner()
    {
        var path = Book(book =>
        {
            var sheet = book.Worksheets[0];
            Fill(sheet, "C4", "Name;Region;;Town", "a;North;;x", "b;;;y", "c;South;;z");
            sheet.MergeCells(sheet.Range["D5:E6"]);
        });
        Assert.Equal("Name;Region;Column3;Town|a;North;;x|b;North;;y|c;South;;z", Show(Read(path)));
    }

    [Fact]
    public void Sheets_that_are_hidden_or_gone()
    {
        var path = Book(book =>
        {
            foreach (var name in new[] { "Second", "Third" }) Fill(book.Worksheets.Add(name), "A1", "Name", name);
            book.Worksheets.Add("Empty");
            book.Worksheets.ActiveWorksheet = book.Worksheets["Second"];
            book.Worksheets[0].Name = "First";
            book.Worksheets["First"].Visible = book.Worksheets["Third"].Visible = false;
            book.ChartSheets.Add("Chart");
        });
        Assert.Equal(["Second", "Empty"], ExcelFile.Sheets(path));
        Assert.Equal("Name|Second", Show(Read(path)));
        Assert.Equal("Name|Third", Show(Read(path, "THIRD")));
        Assert.Empty(Read(path, "Empty").Rows);
        Assert.Contains("no sheet Fourth", Assert.Throws<InvalidDataException>(() => Read(path, "Fourth")).Message);
    }

    [Fact]
    public void One_cell_far_away_does_not_take_the_memory()
    {
        var path = Book(book =>
        {
            Fill(book.Worksheets[0], "A1", "Name", "Anna");
            book.Worksheets[0]["XFD1048576"].Value = "far";
        });
        var table = Read(path);
        Assert.Equal((2, 16_384, "Anna", "far"), (table.Rows.Count, table.Columns.Count, table.Rows[0][0], table.Rows[1][16_383]));
    }

    [Fact]
    public void What_cannot_be_read_says_why()
    {
        var secret = Book(book => Fill(book.Worksheets[0], "A1", "Name"), "secret.xlsx", password: "x");
        Assert.Contains("secret.xlsx has a password", Assert.Throws<InvalidDataException>(() => Read(secret)).Message);
        var old = Path.Combine(folder, "secret.xls");
        using (var book = new Workbook())
        {
            Fill(book.Worksheets[0], "A1", "Name");
            book.SaveDocument(old, DocumentFormat.Xls, new EncryptionSettings { Type = EncryptionType.Compatible, Password = "x" });
        }
        Assert.Contains("secret.xls has a password", Assert.Throws<InvalidDataException>(() => Read(old)).Message);
        foreach (var name in new[] { "no.xlsx", "no.xls", "no.csv", "no.pdf" })
        {
            var path = Path.Combine(folder, name);
            File.WriteAllText(path, "<table><tr><td>a;b</td></tr></table>");
            Assert.Contains($"{name} is not an Excel file", Assert.Throws<InvalidDataException>(() => Read(path)).Message);
        }
        Assert.Throws<FileNotFoundException>(() => Read(Path.Combine(folder, "gone.xlsx")));
    }

    // ---------------------------------------------------------------- writing

    [Fact]
    public void There_and_back_gives_the_same_records()
    {
        object[] values =
        [
            "text", "=1+1", "00012", "'s-Hertogenbosch", "a\nb", true, 1.5m, 0.1f, 200, 9007199254740993L, 12345678901234567890m, double.NaN, new DateTime(2026, 3, 1),
            new DateTime(2026, 3, 1, 14, 30, 0), new DateTime(1885, 5, 10), new TimeOnly(14, 30), 'c', DayOfWeek.Monday, Guid.Empty, new byte[] { 1, 2 }, DBNull.Value
        ];
        object[] expected =
        [
            "text", "=1+1", "00012", "'s-Hertogenbosch", "a\nb", true, 1.5, 0.1, 200.0, "9007199254740993", "12345678901234567890", "NaN", new DateTime(2026, 3, 1),
            new DateTime(2026, 3, 1, 14, 30, 0), "10-5-1885", "14:30", "c", "Monday", Guid.Empty.ToString(), DBNull.Value, DBNull.Value
        ];
        var data = new DataTable();
        for (var c = 0; c < values.Length; c++) data.Columns.Add(c == 0 ? "'s" : $"Column {c}", typeof(object));
        data.Columns.Add("Last");
        data.Rows.Add([.. values, "x"]);
        var path = Path.Combine(folder, "out.xlsx");
        SafeFile.Write(path, stream => ExcelFile.Write(data, stream));

        var table = Read(path);
        Assert.Equal(data.Columns.Cast<DataColumn>().Select(c => c.ColumnName), table.Columns.Cast<DataColumn>().Select(c => c.ColumnName));
        for (var c = 0; c < expected.Length; c++) Assert.Equal((c, expected[c]), (c, table.Rows[0][c] is string text ? text.ReplaceLineEndings("\n") : table.Rows[0][c]));
        using var book = new Workbook();
        book.LoadDocument(path);
        var sheet = book.Worksheets[0];
        Assert.True(sheet["A1"].Font.Bold);
        Assert.False(sheet["A2"].Font.Bold);
        Assert.Contains("14:30", sheet.Cells[1, 13].DisplayText);
        Assert.DoesNotContain(":", sheet.Cells[1, 12].DisplayText);
        Assert.True(sheet.Columns[13].WidthInCharacters > sheet.Columns[12].WidthInCharacters && sheet.Columns[12].WidthInCharacters > 9, $"{sheet.Columns[12].WidthInCharacters} {sheet.Columns[13].WidthInCharacters}");
    }

    [Fact]
    public void A_number_under_a_time_stays_a_number()
    {
        var data = new DataTable();
        data.Columns.Add("Mixed", typeof(object));
        object[] values = [new DateTime(2026, 3, 1, 14, 30, 0), 42.0, DBNull.Value, new DateTime(2026, 3, 1), "x", decimal.MaxValue, double.NegativeInfinity];
        data.Columns.Add("Last");
        foreach (var value in values) data.Rows.Add(value, "x");
        var path = Path.Combine(folder, "out.xlsx");
        SafeFile.Write(path, stream => ExcelFile.Write(data, stream));
        (values[^2], values[^1]) = ("79228162514264337593543950335", double.NegativeInfinity.ToString(CultureInfo.CurrentCulture));
        Assert.Equal(values, Read(path).Rows.Cast<DataRow>().Select(r => r[0]));
    }

    [Fact]
    public void Cancelled_at_the_last_moment_leaves_the_old_file()
    {
        var path = Path.Combine(folder, "out.xlsx");
        File.WriteAllText(path, "old");
        var data = new DataTable { Columns = { "Text" } };
        data.Rows.Add("x");
        using var cancel = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() => SafeFile.Write(path, stream => ExcelFile.Write(data, new CancelOnWrite(stream, cancel), cancel.Token)));
        Assert.Equal("old", File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(folder));
    }

    sealed class CancelOnWrite(Stream to, CancellationTokenSource cancel) : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count) { cancel.Cancel(); to.Write(buffer, offset, count); }
        public override void Write(ReadOnlySpan<byte> buffer) { cancel.Cancel(); to.Write(buffer); }
        public override void WriteByte(byte value) { cancel.Cancel(); to.WriteByte(value); }
    }

    [Fact]
    public void What_does_not_fit_is_refused_and_the_old_file_stays()
    {
        var path = Path.Combine(folder, "out.xlsx");
        File.WriteAllText(path, "old");
        var data = new DataTable { Columns = { "Text" } };
        data.Rows.Add(new string('x', 32_768));
        Assert.Contains("Text has a text of 32768", Assert.Throws<InvalidDataException>(() => SafeFile.Write(path, stream => ExcelFile.Write(data, stream))).Message);
        var wide = new DataTable();
        for (var c = 0; c < 16_385; c++) wide.Columns.Add($"{c}");
        Assert.Contains("16385 fields", Assert.Throws<InvalidDataException>(() => SafeFile.Write(path, stream => ExcelFile.Write(wide, stream))).Message);
        Assert.Equal("old", File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(folder));
    }

    [Fact]
    public void Many_records_do_not_take_minutes()
    {
        var data = new DataTable();
        for (var c = 0; c < 8; c++) data.Columns.Add($"Column {c}", typeof(object));
        for (var r = 0; r < 50_000; r++) data.Rows.Add(r, $"Text {r}", r * 1.5m, new DateTime(2026, 1, 1).AddHours(r), DBNull.Value, "=1", true, "00012");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var path = Path.Combine(folder, "large.xlsx");
        SafeFile.Write(path, stream => ExcelFile.Write(data, stream));
        Assert.Equal(50_000, Read(path).Rows.Count);
        Assert.InRange(watch.Elapsed.TotalSeconds, 0, 30); // 4 seconds here
    }

    // ---------------------------------------------------------------- the window

    static IEnumerable<Control> All(Control control) => control.Controls.Cast<Control>().SelectMany(c => All(c).Prepend(c));

    static void Pump(Func<bool> until)
    {
        for (var tries = 0; !until(); tries++)
        {
            Assert.True(tries < 1000, "It takes too long");
            Application.DoEvents();
            Thread.Sleep(10);
        }
    }

    [Fact]
    public void The_window_lists_the_sheets_and_keeps_the_choice() => DocumentToolsTests.With("", async (_, _) =>
    {
        string Two(string name, string second) => Book(book =>
        {
            Fill(book.Worksheets[0], "A1", "Name", name);
            Fill(book.Worksheets.Add(second), "A1", "Name", second);
        }, name + ".xlsx");
        var (guests, other) = (Two("Guests", "Towns"), Two("Other", "Rest"));
        MergeSource[] sources =
        [
            new() { Name = "Towns", Kind = SourceKind.Excel, FilePath = guests, Sheet = "Towns", HasHeader = false },
            new() { Name = "Text", FilePath = Path.Combine(folder, "a.csv"), Delimiter = ';' },
            new() { Name = "First", Kind = SourceKind.Excel, FilePath = guests }
        ];
        using var form = new DataSourceForm(sources, "Towns");
        form.Show();
        var list = All(form).OfType<ListBoxControl>().Single();
        var grid = All(form).OfType<DevExpress.XtraGrid.GridControl>().Single();
        var boxes = All(form).OfType<ComboBoxEdit>().ToList();
        var (kind, delimiter, sheets) = (boxes[0], boxes[1], boxes[2]);
        var file = All(form).OfType<ButtonEdit>().Single(e => e.GetType() == typeof(ButtonEdit));
        string? First() => ((DataTable?)grid.DataSource)?.Rows[0][0].ToString();

        Assert.False(All(form).OfType<SimpleButton>().Single(b => b.Text == "Connect").Visible); // nothing of a database
        Assert.Equal((false, true), (delimiter.Visible, sheets.Visible));

        // Looking around changes nothing.
        foreach (var i in new[] { 1, 2, 0, 1, 0 })
        {
            list.SelectedIndex = i;
            Application.DoEvents();
            Assert.Equal(sources, form.Sources);
            Assert.Equal((i == 1, i != 1), (delimiter.Visible, sheets.Visible));
            Assert.Equal(i == 0 ? "Towns" : "", sheets.Text);
            Assert.Empty(sheets.Properties.Items);
        }

        // Opening the list reads the names, and leaves the choice alone.
        var opened = 0; // not IsPopupOpen: it closes when a window of another test comes to the front
        sheets.Popup += (_, _) => opened++;
        sheets.ShowPopup();
        Pump(() => opened > 0);
        Assert.Equal(["Sheet1", "Towns"], sheets.Properties.Items.Cast<string>());
        sheets.ClosePopup();
        Assert.Equal(sources, form.Sources);

        // Another sheet shows its records.
        sheets.SelectedIndex = 0;
        Pump(() => list.Enabled);
        Assert.Equal("Name", First());
        Assert.Equal("Sheet1", form.Sources[0].Sheet);

        // Another file has other sheets.
        file.Text = other;
        Assert.Equal((other, "", 0), (form.Sources[0].FilePath, form.Sources[0].Sheet, sheets.Properties.Items.Count));
        All(form).OfType<SimpleButton>().Single(b => b.Text == "Preview").PerformClick();
        Pump(() => list.Enabled);
        Assert.Equal(["Sheet1", "Rest"], sheets.Properties.Items.Cast<string>());

        // Another kind has none; a file that is no workbook says so and opens no empty list.
        sheets.SelectedIndex = 1;
        Pump(() => list.Enabled);
        kind.SelectedIndex = 0;
        Assert.Equal(new MergeSource { Name = "Towns", FilePath = other, HasHeader = false }, form.Sources[0]);
        (kind.SelectedIndex, file.Text) = (1, Path.Combine(folder, "a.csv"));
        sheets.ShowPopup();
        Pump(() => list.Enabled);
        Assert.Equal(1, opened);
        Assert.Contains(All(form).OfType<LabelControl>(), l => l.Text == "a.csv is not an Excel file.");
        Assert.Equal(sources[1..], form.Sources[1..]);
    });
}
