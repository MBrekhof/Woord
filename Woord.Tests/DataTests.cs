using System.Data;
using System.Globalization;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraRichEdit;
using DevExpress.XtraRichEdit.API.Native;
using Woord.Ai;
using Woord.MailMerge;

namespace Woord.Tests;

/// <summary>The named sources in the settings and in their window, and records as a table.</summary>
public sealed class DataTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("woord-data").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    string Csv(string name, string text)
    {
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, text);
        return path;
    }

    // ---------------------------------------------------------------- settings

    [Theory]
    [InlineData("""{ "Kind": "Csv", "FilePath": "C:\\data\\Guests.csv" }""", "Guests")]
    [InlineData("""{ "Kind": "Csv", "FilePath": "C:\\data\\.csv" }""", "Text file (CSV)")]
    [InlineData("""{ "Kind": "PostgreSql", "ConnectionString": "Host=x" }""", "PostgreSQL")]
    [InlineData("""{ "Kind": "SqlServer", "Query": "SELECT 1" }""", "SQL Server")]
    [InlineData("""{ "Kind": "Csv", "HasHeader": true }""", null)]
    public void The_source_from_before_the_list_is_taken_over_once(string old, string? name)
    {
        var path = Csv("settings.json", $$"""{ "MergeSource": {{old}}, "MergeFilePattern": "x" }""");
        var settings = AppSettings.Load(path);
        Assert.Equal(name == null ? [] : [name], settings.DataSources.Select(s => s.Name));
        Assert.Equal(name ?? "", settings.ActiveDataSource);

        AppSettings.Update(s => s.DataSources = [], path);
        Assert.DoesNotContain("\"MergeSource\"", File.ReadAllText(path));
        Assert.Empty(AppSettings.Load(path).DataSources); // removed is removed
    }

    [Fact]
    public void A_name_is_not_given_twice()
    {
        MergeSource source = new() { FilePath = @"C:\Guests.csv" };
        Assert.Equal("Guests 3", source.Named(["guests", "GUESTS 2"]).Name);
        Assert.Equal("Mine", (source with { Name = "Mine" }).Named(["Mine"]).Name);
    }

    // ---------------------------------------------------------------- the window

    static IEnumerable<Control> All(Control control) => control.Controls.Cast<Control>().SelectMany(c => All(c).Prepend(c));
    static SimpleButton Button(Form form, string text) => All(form).OfType<SimpleButton>().Single(b => b.Text == text);
    static T Edit<T>(Form form, int index = 0) where T : BaseEdit => All(form).OfType<T>().Where(e => e.GetType() == typeof(T)).ElementAt(index);
    static string[] Names(Form form) => [.. All(form).OfType<ListBoxControl>().Single().Items.Cast<object>().Select(i => i.ToString()!)];

    static void Pump(Func<bool> until)
    {
        for (var tries = 0; !until(); tries++)
        {
            Assert.True(tries < 500, "It takes too long");
            Application.DoEvents();
            Thread.Sleep(10);
        }
    }

    [Fact]
    public void The_window_keeps_the_sources_apart() => DocumentToolsTests.With("", async (_, _) =>
    {
        var (guests, empty) = (Csv("Guests.csv", "Name;Town\nAnna;Breda\n"), Csv("Empty.csv", "Name\n"));
        MergeSource[] sources =
        [
            new() { Name = "Guests", FilePath = guests },
            new() { Name = "Empty", FilePath = empty, Delimiter = ',', HasHeader = false },
            new() { Name = "Sales", Kind = SourceKind.Sqlite, ConnectionString = "x.db", Query = "SELECT 1" }
        ];
        using var form = new DataSourceForm(sources, "Empty");
        form.Show();
        var list = All(form).OfType<ListBoxControl>().Single();
        var grid = All(form).OfType<DevExpress.XtraGrid.GridControl>().Single();
        Assert.Equal(1, list.SelectedIndex);

        // Only looking around changes nothing and reads nothing.
        foreach (var i in new[] { 0, 1, 2, 1, 0 })
        {
            list.SelectedIndex = i;
            Application.DoEvents();
            Assert.True(Button(form, "Preview").Enabled);
            Assert.Null(grid.DataSource);
            Assert.Equal(sources, form.Sources);
        }

        // A preview goes when another source is chosen.
        Button(form, "Preview").PerformClick();
        Assert.False(list.Enabled);
        Assert.False(Button(form, "Save").Enabled);
        Pump(() => list.Enabled);
        Assert.Equal(1, ((DataTable)grid.DataSource!).Rows.Count);
        list.SelectedIndex = 1;
        Assert.Null(grid.DataSource);

        // What is typed belongs to the chosen source.
        Edit<TextEdit>(form).Text = "guests";
        Assert.Equal(["Guests", "guests", "Sales"], Names(form));
        Button(form, "Save").PerformClick();
        Assert.Equal(DialogResult.None, form.DialogResult);
        Assert.Contains(All(form).OfType<LabelControl>(), l => l.Text == "There is already a source with the name guests.");
        Button(form, "Use this data").PerformClick(); // reads nothing either
        Assert.True(list.Enabled);
        Assert.Null(form.Records);

        // Without a name it gets one, and a new source takes over the connection.
        Edit<TextEdit>(form).Text = "";
        Assert.Equal(["Guests", "Empty", "Sales"], Names(form));
        list.SelectedIndex = 2;
        Button(form, "Add").PerformClick();
        Assert.Equal(["Guests", "Empty", "Sales", "SQLite"], Names(form));
        Assert.Equal(new MergeSource { Kind = SourceKind.Sqlite, ConnectionString = "x.db" }, form.Sources[3]);

        // No records: the window stays open.
        list.SelectedIndex = 1;
        Edit<CheckEdit>(form).Checked = true;
        Pump(() => list.Enabled);
        Button(form, "Use this data").PerformClick();
        Pump(() => list.Enabled);
        Assert.Null(form.Records);
        Assert.Equal(DialogResult.None, form.DialogResult);

        list.SelectedIndex = 0;
        Button(form, "Use this data").PerformClick();
        Pump(() => form.Records != null);
        Assert.Equal(("Guests", "Breda", DialogResult.OK), (form.Source!.Name, form.Records!.Rows[0]["Town"], form.DialogResult));
        Assert.Equal("Guests", sources[0].Name);
        Assert.Equal(3, sources.Length);
    });

    [Fact]
    public void The_window_starts_with_one_empty_source_and_never_saves_it() => DocumentToolsTests.With("", async (_, _) =>
    {
        using var form = new DataSourceForm([], "");
        form.Show();
        Assert.Single(form.Sources);
        Button(form, "Remove").PerformClick();
        Assert.False(Button(form, "Use this data").Enabled);
        Assert.True(Button(form, "Save").Enabled);
        Button(form, "Add").PerformClick();
        Button(form, "Save").PerformClick();
        Assert.Equal(DialogResult.OK, form.DialogResult);
        Assert.Empty(form.Sources);

        // But not one that has a name already.
        Button(form, "Add").PerformClick();
        Edit<TextEdit>(form).Text = "Invoices";
        Button(form, "Add").PerformClick();
        Button(form, "Save").PerformClick();
        Assert.Equal(["Invoices"], form.Sources.Select(s => s.Name));
        Assert.Null(form.Records);
    });

    /// <summary>In the real window, started by AutosaveTests because a process can have only one.</summary>
    internal static void InForm1(string folder)
    {
        string Write(string name, string text) { var path = Path.Combine(folder, name); File.WriteAllText(path, text); return path; }
        MergeSource guests = new() { Name = "Guests", FilePath = Write("guests.csv", "Name,Town\nAnna,Breda\nBob,Ede\n") }, empty = new() { Name = "Empty", FilePath = Write("empty.csv", "Name\n") },
            towns = new() { Name = "Towns", FilePath = Write("towns.csv", "Name\nGouda\n") };
        new AppSettings { DataSources = [guests, empty, towns], ActiveDataSource = "Guests" }.Save();
        using var form = new Form1();
        form.Show();
        var editor = form.Controls.OfType<RichEditControl>().Single();
        var choice = form.sourceChoice;
        string Info() => form.dataInfo.Caption;
        void Load(string name) { var task = form.LoadSource(name); Pump(() => task.IsCompleted); task.GetAwaiter().GetResult(); }

        // Nothing is read at the start, and the list does not pretend it was.
        Assert.Null(choice.EditValue);
        Assert.Equal("No data", Info());

        // Choosing in the list reads. A saved document with a merge field stays saved.
        editor.Document.AppendText("Dear ");
        editor.Document.Fields.Create(editor.Document.Range.End, "MERGEFIELD Name");
        editor.Modified = false;
        choice.EditValue = "Guests";
        Pump(() => Info() == "Guests: 2 records, 2 fields");
        Assert.Equal("Guests", choice.EditValue);
        Assert.Contains("Anna", editor.Text);
        Load("Towns");
        Assert.Contains("Gouda", editor.Text);
        Assert.False(editor.Modified);
        Assert.Equal(("Towns", "Towns"), (choice.EditValue, AppSettings.Load().ActiveDataSource));

        // What cannot be read, has no records or is gone leaves everything as it was.
        void Stays() => Assert.Equal(("Towns", "Towns: 1 records, 1 fields", "Towns"), (choice.EditValue, Info(), AppSettings.Load().ActiveDataSource));
        Assert.Contains("no records", Assert.Single(AutosaveTests.Answer(DialogResult.OK, () => Load("Empty"))));
        Stays();
        File.Delete(guests.FilePath);
        Assert.Contains("Guests could not be read", Assert.Single(AutosaveTests.Answer(DialogResult.OK, () => Load("Guests"))));
        Stays();
        AppSettings.Update(s => s.DataSources.RemoveAt(0)); // by another window
        Load("Guests");
        Stays();

        // Settings that cannot be read right now, and a window that is open: the choice goes back as well.
        choice.EditValue = null;
        using (File.Open(AppSettings.DefaultPath, FileMode.Open, FileAccess.Read, FileShare.None)) Load("Guests");
        Assert.Equal("Towns", choice.EditValue);
        choice.EditValue = null;
        using (var dialog = new Form { Opacity = 0, ShowInTaskbar = false })
        {
            dialog.Shown += (_, _) => { Load("Empty"); dialog.Close(); };
            dialog.ShowDialog(form);
        }
        Stays();

        // The records are no longer those of the source with this name.
        AppSettings.Update(s => s.DataSources[1] = towns with { HasHeader = false });
        Load("Guests");
        Assert.Null(choice.EditValue);
        Assert.Equal("Towns: 1 records, 1 fields", Info());
        editor.Modified = false;
    }

    // ---------------------------------------------------------------- the table

    static DataTable Data()
    {
        var data = new DataTable();
        foreach (var (name, type) in new (string, Type)[] { ("Text", typeof(string)), ("Csv number", typeof(string)), ("Code", typeof(string)), ("Amount", typeof(object)), ("Day", typeof(object)), ("Moment", typeof(object)) }) data.Columns.Add(name, type);
        data.Rows.Add(" a  <b>x</b>\ty ", "12.5", "0012", 1.5m, new DateTime(2026, 3, 1), new DateTime(2026, 3, 1));
        data.Rows.Add("one\ntwo", "", "0013", DBNull.Value, DBNull.Value, new DateTime(2026, 3, 1, 14, 30, 0));
        data.Rows.Add(DBNull.Value, "3", "14", 200, new DateTime(2026, 3, 2), DBNull.Value);
        return data;
    }

    static bool Insert(RichEditControl editor, DataTable? data = null, int max = 1000) => new DocumentTools(editor, () => null).InsertTable(data ?? Data(), max);
    static string Cell(SubDocument part, Table table, int row, int column) => part.GetText(table[row, column].Range).ReplaceLineEndings("\n").TrimEnd('\n');
    static string Lines(RichEditControl editor) => editor.Document.Text.ReplaceLineEndings("|").TrimEnd('|');

    [Fact]
    public void Records_become_a_table() => DocumentToolsTests.With("Before.\r\nAfter.", async (editor, _) =>
    {
        CultureInfo.CurrentCulture = new CultureInfo("nl-NL") { DateTimeFormat = { ShortDatePattern = "d-M-yyyy", ShortTimePattern = "HH:mm" } };
        editor.Document.CaretPosition = editor.Document.CreatePosition(3);
        Assert.True(Insert(editor));
        var (document, table) = (editor.Document, editor.Document.Tables.Single());
        Assert.Equal((4, 6), (table.Rows.Count, table.Rows[0].Cells.Count));
        string[][] expected =
        [
            ["Text", "Csv number", "Code", "Amount", "Day", "Moment"],
            [" a  <b>x</b>\ty ", "12.5", "0012", "1,5", "1-3-2026", "1-3-2026 00:00"],
            ["one\ntwo", "", "0013", "", "", "1-3-2026 14:30"],
            ["", "3", "14", "200", "2-3-2026", ""]
        ];
        for (var r = 0; r < 4; r++)
            for (var c = 0; c < 6; c++)
            {
                Assert.Equal((r, c, expected[r][c]), (r, c, Cell(document, table, r, c)));
                Assert.Equal((r, c, c is 1 or 3 ? ParagraphAlignment.Right : ParagraphAlignment.Left), (r, c, document.Paragraphs.Get(table[r, c].Range.Start).Alignment));
            }
        Assert.True(table.FirstRow.RepeatAsHeaderRow);
        bool? Bold(int row) { var p = document.BeginUpdateCharacters(table.Rows[row].Range); try { return p.Bold; } finally { document.EndUpdateCharacters(p); } }
        Assert.Equal((true, false), (Bold(0), Bold(1)));
        Assert.StartsWith("Before.", document.Text);
        Assert.EndsWith("After.", document.Text.TrimEnd());
        editor.Undo();
        Assert.Equal("Before.|After.", Lines(editor));
        Assert.Empty(document.Tables);

        Assert.True(Insert(editor, max: 2));
        Assert.Equal(3, document.Tables.Single().Rows.Count);
    });

    [Fact]
    public void A_large_table_does_not_take_minutes() => DocumentToolsTests.With("", async (editor, _) =>
    {
        var data = new DataTable();
        for (var c = 0; c < 8; c++) data.Columns.Add($"Column {c}");
        for (var r = 0; r < 1200; r++) data.Rows.Add([.. Enumerable.Range(0, 8).Select(c => $"{r * c}")]);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.True(Insert(editor, data));
        Assert.Equal(1001, editor.Document.Tables.Single().Rows.Count);
        Assert.InRange(watch.Elapsed.TotalSeconds, 0, 20); // 1 second here, and more than a minute when every cell is laid out by itself
    });

    [Fact]
    public void Tables_after_each_other_stay_apart() => DocumentToolsTests.With("", async (editor, _) =>
    {
        Assert.True(Insert(editor));
        editor.Document.CaretPosition = editor.Document.CreatePosition(editor.Document.Range.End.ToInt() - 1); // the empty line after it
        var one = new DataTable { Columns = { "Only" } };
        one.Rows.Add("x");
        Assert.True(Insert(editor, one));
        Assert.Equal([4, 2], editor.Document.Tables.Select(t => t.Rows.Count));
        Assert.Equal(("Text", "Only"), (Cell(editor.Document, editor.Document.Tables[0], 0, 0), Cell(editor.Document, editor.Document.Tables[1], 0, 0)));
        editor.Undo();
        Assert.Single(editor.Document.Tables);
    });

    [Fact]
    public void After_a_selected_paragraph_the_table_does_not_go_into_the_next_table() => DocumentToolsTests.With("Before.", async (editor, _) =>
    {
        var document = editor.Document;
        document.AppendText("\r\n");
        document.Tables.Create(document.Paragraphs[1].Range.Start, 2, 2);
        document.Selection = document.Paragraphs[0].Range; // with the mark, as a triple click does
        Assert.True(Insert(editor));
        Assert.Equal([4, 2], document.Tables.OrderBy(t => t.Range.Start.ToInt()).Select(t => t.Rows.Count));
        Assert.All(document.Tables, t => Assert.Equal(0, t.NestingLevel));
        Assert.StartsWith("Before.", document.Text);
    });

    [Fact]
    public void A_table_can_go_in_a_cell_but_not_over_selected_cells() => DocumentToolsTests.With("", async (editor, _) =>
    {
        var document = editor.Document;
        var outer = document.Tables.Create(document.Range.Start, 2, 2);
        document.InsertText(outer[0, 0].Range.Start, "first");
        foreach (var column in new[] { 0, 1 }) // with text in it, and empty
        {
            document.CaretPosition = document.Tables[0][0, column].Range.Start;
            Assert.True(Insert(editor));
            Assert.Equal(4, document.Tables[0][0, column].Range.Length > 0 ? document.Tables[^1].Rows.Count : 0);
        }
        Assert.Equal(3, document.Tables.Count);
        Assert.Equal((2, 2), (document.Tables[0].Rows.Count, document.Tables[0].Rows[0].Cells.Count));

        document.Selection = document.CreateRange(document.Tables[0].Rows[1].Range.Start, document.Tables[0].Rows[1].Range.Length);
        Assert.False(Insert(editor));
        Assert.Equal(3, document.Tables.Count);
    });

    [Fact]
    public void A_table_can_go_in_a_header() => DocumentToolsTests.With("Text", async (editor, _) =>
    {
        editor.CreateCommand(DevExpress.XtraRichEdit.Commands.RichEditCommandId.EditPageHeader).Execute();
        Assert.True(Insert(editor));
        Assert.Empty(editor.Document.Tables);
        var header = editor.Document.Sections[0].BeginUpdateHeader();
        var (count, text) = (header.Tables.Count, header.Tables.Count > 0 ? Cell(header, header.Tables[0], 0, 1) : "");
        editor.Document.Sections[0].EndUpdateHeader(header);
        Assert.Equal((1, "Csv number"), (count, text));
    });

    [Fact]
    public void A_heading_a_list_a_field_and_selected_text_stay_as_they_are() => DocumentToolsTests.With("Dear .\r\nItem\r\nHead", async (editor, _) =>
    {
        var document = editor.Document;
        var heading = document.ParagraphStyles.CreateNew();
        (heading.Name, heading.OutlineLevel) = ("Head", 1);
        document.ParagraphStyles.Add(heading);
        document.Paragraphs[2].Style = heading;
        document.Paragraphs.AddParagraphsToList(document.Paragraphs[1].Range, document.NumberingLists.Add(document.AbstractNumberingLists.Add().Index), 0);
        document.Fields.Create(document.CreatePosition(5), "MERGEFIELD Name");
        foreach (var paragraph in new[] { 2, 1, 0 })
        {
            var range = document.Paragraphs[paragraph].Range;
            document.CaretPosition = document.CreatePosition(range.Start.ToInt() + (paragraph == 0 ? 7 : 1)); // in the field
            if (paragraph == 1) document.Selection = document.CreateRange(range.Start, 3);
            Assert.True(Insert(editor));
            var cell = document.Paragraphs.Get(document.Tables[0][1, 0].Range.Start);
            Assert.Equal((paragraph, false, 0), (paragraph, cell.IsInList, cell.OutlineLevel));
        }
        Assert.Equal(3, document.Tables.Count);
        Assert.All(document.Tables, t => Assert.Equal(4, t.Rows.Count));
        Assert.Equal("MERGEFIELD Name", document.GetText(Assert.Single(document.Fields).CodeRange).Trim());
        Assert.Contains("Item", document.Text);
    });

    [Fact]
    public void A_protected_document_gets_no_table_and_tracking_shows_only_the_table() => DocumentToolsTests.With("Text", async (editor, _) =>
    {
        var document = editor.Document;
        document.Protect("secret");
        Assert.False(Insert(editor));
        document.Unprotect();
        editor.ReadOnly = true;
        Assert.False(Insert(editor));
        editor.ReadOnly = false;
        Assert.Empty(document.Tables);

        (document.TrackChanges.Enabled, document.TrackChanges.TrackFormatting) = (true, true);
        Assert.True(Insert(editor));
        Assert.True(document.TrackChanges.TrackFormatting);
        Assert.NotEmpty(document.Revisions);
        Assert.Equal("Inserted TableRowInserted", string.Join(" ", document.Revisions.Select(r => r.Type).Distinct().Order()));
        document.Revisions.RejectAll();
        Assert.Empty(document.Tables);
    });
}
