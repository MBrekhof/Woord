using System.Data;
using System.Text;
using DevExpress.XtraRichEdit;
using DevExpress.XtraRichEdit.API.Native;
using Microsoft.Data.Sqlite;
using Woord.MailMerge;

namespace Woord.Tests;

public sealed class MailMergeTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("woord-test").FullName;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(folder, recursive: true);
    }

    Task<DataTable> Csv(byte[] content, MergeSource? options = null, int limit = int.MaxValue)
    {
        var path = Path.Combine(folder, "data.csv");
        File.WriteAllBytes(path, content);
        return ((options ?? new()) with { FilePath = path }).LoadAsync(limit);
    }

    Task<DataTable> Csv(string content, MergeSource? options = null) => Csv(Encoding.UTF8.GetBytes(content), options);

    [Fact]
    public async Task Csv_with_quotes_line_breaks_and_leading_zeros()
    {
        var t = await Csv("Name;Zip;Note\r\n\"Smith; John\";01234;\"two\nlines \"\"quoted\"\"\"\r\nAnna;5;\r\n");
        Assert.Equal(["Name", "Zip", "Note"], t.Columns.Cast<DataColumn>().Select(c => c.ColumnName));
        Assert.Equal(["Smith; John", "01234", "two\nlines \"quoted\""], t.Rows[0].ItemArray.Select(v => ((string)v!).ReplaceLineEndings("\n")));
        Assert.Equal(2, t.Rows.Count);
    }

    [Theory]
    [InlineData("a,b\n1,2\n", ',')]
    [InlineData("a;b\n1,5;2,5\n3,5;4,5\n", ';')]
    [InlineData("a\tb\n1\t2\n", '\t')]
    [InlineData("\"x,y,z\";b\n\"1,2,3\";2\n", ';')]
    [InlineData("name\nAnna\n", ',')]
    public void Finds_the_delimiter(string text, char expected) => Assert.Equal(expected, MergeSource.DetectDelimiter(text));

    [Fact]
    public async Task Csv_from_excel_in_the_windows_code_page()
    {
        var t = await Csv([.. "Name\r\nJos"u8, 0xE9, (byte)' ', 0x80]);
        Assert.Equal("José €", t.Rows[0][0]);
    }

    [Fact]
    public async Task Csv_with_double_and_missing_column_names_and_uneven_rows()
    {
        var t = await Csv("Name,Name,\nA,B,C,D\nE\n");
        Assert.Equal(["Name", "Name2", "Column3", "Column4"], t.Columns.Cast<DataColumn>().Select(c => c.ColumnName));
        Assert.Equal("D", t.Rows[0][3]);
        Assert.Equal(DBNull.Value, t.Rows[1][1]);
    }

    [Fact]
    public async Task Csv_without_header_keeps_the_first_line()
    {
        var t = await Csv("A,B\nC,D\n", new() { HasHeader = false });
        Assert.Equal(2, t.Rows.Count);
        Assert.Equal("Column1", t.Columns[0].ColumnName);
    }

    [Fact]
    public async Task Csv_the_way_excel_makes_it()
    {
        var t = await Csv("sep=;\r\n\"First\nname\"; City \r\nAnna;a,b,c\r\n;\r\n ; \r\nBob;Delft\r\n");
        Assert.Equal(["First name", "City"], t.Columns.Cast<DataColumn>().Select(c => c.ColumnName));
        Assert.Equal(["Anna", "Bob"], t.Rows.Cast<DataRow>().Select(r => r[0]));
    }

    [Fact]
    public async Task An_unclosed_quote_gives_a_short_message()
    {
        var e = await Assert.ThrowsAsync<InvalidDataException>(() => Csv("Name;City\n\"Anna;Utrecht\n" + string.Concat(Enumerable.Repeat("Bob;Delft\n", 3000))));
        Assert.StartsWith("Line 2 has a quotation mark in the wrong place:\n\"Anna;Utrecht", e.Message);
        Assert.InRange(e.Message.Length, 100, 200);
    }

    [Fact]
    public void Moments_become_local_dates_that_a_field_can_format()
    {
        var utc = new DateTime(2026, 7, 1, 22, 0, 0, DateTimeKind.Utc);
        Assert.Equal(utc.ToLocalTime(), MergeSource.Printable(utc));
        Assert.Equal(new DateTime(2026, 7, 1, 9, 30, 0), MergeSource.Printable(new DateTimeOffset(2026, 7, 1, 9, 30, 0, TimeSpan.FromHours(5))));
        Assert.Equal(utc.ToLocalTime(), MergeSource.Printable(new DateTimeOffset(utc)));
        Assert.Equal(new DateTime(2026, 7, 1), MergeSource.Printable(new DateOnly(2026, 7, 1)));
    }

    MergeSource Database()
    {
        var path = Path.Combine(folder, "data.db");
        using var c = new SqliteConnection($"Data Source={path}");
        c.Open();
        using var command = c.CreateCommand();
        command.CommandText = "CREATE TABLE \"My Table\" (Name TEXT, Amount REAL); INSERT INTO \"My Table\" VALUES ('Anna', 12.5), ('Bob', NULL), ('Carl', 3);";
        command.ExecuteNonQuery();
        return new() { Kind = SourceKind.Sqlite, ConnectionString = path };
    }

    [Fact]
    public async Task Database_lists_tables_and_reads_a_query()
    {
        var source = Database();
        var table = Assert.Single(await source.TablesAsync());
        var t = await (source with { Query = $"SELECT * FROM {table}" }).LoadAsync();
        Assert.Equal(3, t.Rows.Count);
        Assert.Equal(12.5, t.Rows[0]["Amount"]);
        Assert.Equal(2, (await (source with { Query = $"SELECT * FROM {table}" }).LoadAsync(limit: 2)).Rows.Count);
    }

    [Fact]
    public async Task A_query_that_changes_data_changes_nothing()
    {
        var source = Database();
        var writable = source with { ConnectionString = $"Data Source={source.ConnectionString}", Query = "DELETE FROM \"My Table\" RETURNING Name" };
        await writable.LoadAsync();
        Assert.Equal(3, (await (source with { Query = "SELECT * FROM \"My Table\"" }).LoadAsync()).Rows.Count);
    }

    static DataTable People()
    {
        var t = new DataTable();
        t.Columns.Add("Name");
        t.Columns.Add("City");
        t.Rows.Add("Anna", "Utrecht");
        t.Rows.Add("Bob", "Delft");
        t.Rows.Add("Anna", "Breda");
        return t;
    }

    static byte[] Template()
    {
        using var server = new RichEditDocumentServer();
        var d = server.Document;
        d.AppendText("Dear ");
        d.Fields.Create(d.Range.End, "MERGEFIELD Name");
        d.AppendText(" from ");
        d.Fields.Create(d.Range.End, "MERGEFIELD City");
        return server.SaveDocument(DocumentFormat.OpenXml);
    }

    static string Text(string path)
    {
        using var server = new RichEditDocumentServer();
        server.LoadDocument(path);
        return server.Text;
    }

    [Fact]
    public void One_file_has_every_record()
    {
        var path = Path.Combine(folder, "all.docx");
        MergeOutput.OneFile(Template(), People(), path);
        var text = Text(path);
        Assert.Contains("Dear Anna from Utrecht", text);
        Assert.Contains("Dear Bob from Delft", text);
        Assert.Contains("Dear Anna from Breda", text);
    }

    [Fact]
    public void Every_letter_in_one_file_stands_on_its_own()
    {
        using var server = new RichEditDocumentServer();
        var d = server.Document;
        d.AppendText("Dear ");
        d.Fields.Create(d.Range.End, "MERGEFIELD Name");
        var header = d.Sections[0].BeginUpdateHeader();
        header.Fields.Create(header.Range.End, "MERGEFIELD City");
        d.Sections[0].EndUpdateHeader(header);
        var footer = d.Sections[0].BeginUpdateFooter();
        footer.AppendText("page ");
        footer.Fields.Create(footer.Range.End, "PAGE");
        d.Sections[0].EndUpdateFooter(footer);
        d.AppendSection().StartType = SectionStartType.Continuous;
        d.AppendText("Two columns");
        var path = Path.Combine(folder, "all letters.docx");
        MergeOutput.OneFile(server.SaveDocument(DocumentFormat.OpenXml), People(), path);

        using var merged = new RichEditDocumentServer();
        merged.LoadDocument(path);
        Assert.Equal(3, merged.DocumentLayout.GetPageCount());
        Assert.Equal(6, merged.Document.Sections.Count);
        foreach (var (letter, city) in new[] { "Utrecht", "Delft", "Breda" }.Index())
        {
            var section = merged.Document.Sections[letter * 2];
            header = section.BeginUpdateHeader();
            Assert.Equal(city, header.GetText(header.Range).Trim());
            section.EndUpdateHeader(header);
            Assert.Equal((false, 1), (section.PageNumbering.ContinueNumbering, section.PageNumbering.FirstPageNumber));
            Assert.Equal(SectionStartType.Continuous, merged.Document.Sections[letter * 2 + 1].StartType);
        }
    }

    [Fact]
    public void Cancel_during_the_save_leaves_the_old_file()
    {
        var path = Path.Combine(folder, "letters.docx");
        File.WriteAllText(path, "mine");
        using var cancel = new CancellationTokenSource();
        var last = new StopAt(3, cancel);
        Assert.ThrowsAny<OperationCanceledException>(() => MergeOutput.OneFile(Template(), People(), path, last, cancel.Token));
        Assert.Equal("mine", File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(folder));
    }

    sealed class StopAt(int record, CancellationTokenSource cancel) : IProgress<int>
    {
        public void Report(int value) { if (value == record) cancel.Cancel(); }
    }

    [Fact]
    public void Cancel_while_the_file_is_written_leaves_the_old_file()
    {
        var path = Path.Combine(folder, "letters.docx");
        File.WriteAllText(path, "mine");
        using var server = new RichEditDocumentServer { Text = "new" };
        Assert.ThrowsAny<OperationCanceledException>(() => MergeOutput.Save(server, path, overwrite: true, new CancellationToken(canceled: true)));
        Assert.Equal("mine", File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(folder));
    }

    [Fact]
    public void Numbered_lists_start_again_in_every_letter()
    {
        using var server = new RichEditDocumentServer();
        var d = server.Document;
        d.AppendText("first\nsecond");
        var list = d.AbstractNumberingLists.Add();
        list.NumberingType = NumberingType.Simple;
        list.Levels[0].DisplayFormatString = "{0}.";
        d.NumberingLists.Add(0);
        foreach (var p in d.Paragraphs) p.ListIndex = 0;
        var path = Path.Combine(folder, "lists.docx");
        MergeOutput.OneFile(server.SaveDocument(DocumentFormat.OpenXml), People(), path);
        using var merged = new RichEditDocumentServer();
        merged.LoadDocument(path);
        Assert.Equal(3, merged.Text.Split("1.").Length - 1);
        Assert.DoesNotContain("3.", merged.Text);
    }

    [Fact]
    public async Task A_database_file_may_have_an_equals_sign_in_its_name()
    {
        var source = Database();
        var path = Path.Combine(folder, "a=1.db");
        SqliteConnection.ClearAllPools();
        File.Copy(source.ConnectionString, path);
        Assert.Equal(3, (await (source with { ConnectionString = path, Query = "SELECT * FROM \"My Table\"" }).LoadAsync()).Rows.Count);
    }

    [Fact]
    public void Dates_in_file_names_are_readable()
    {
        var t = new DataTable();
        t.Columns.Add("On", typeof(object));
        t.Rows.Add(new DateTime(2026, 2, 1));
        Assert.Equal("Letter 2026-02-01", MergeOutput.FileName("Letter {On}", t.Rows[0], 0));
    }

    [Fact]
    public void File_per_record_numbers_double_names_and_replaces_nothing()
    {
        File.WriteAllText(Path.Combine(folder, "Letter Bob.docx"), "mine");
        MergeOutput.FilePerRecord(Template(), People(), folder, "Letter {Name}", ".docx");
        Assert.Equal(["Letter Anna (2).docx", "Letter Anna.docx", "Letter Bob (2).docx", "Letter Bob.docx"],
            Directory.GetFiles(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(folder, "Letter Bob.docx")));
        Assert.Contains("Dear Anna from Breda", Text(Path.Combine(folder, "Letter Anna (2).docx")));
    }

    [Theory]
    [InlineData("nl-NL", "Dear 26-12-2026")]
    [InlineData("en-US", "Dear 12/26/2026")]
    public void Dates_follow_the_windows_settings(string culture, string expected)
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new(culture);
        try
        {
            var t = new DataTable();
            t.Columns.Add("Name", typeof(object));
            t.Rows.Add(new DateTime(2026, 12, 26));
            var path = Path.Combine(folder, "date.docx");
            MergeOutput.OneFile(Template(), t, path);
            Assert.StartsWith(expected, Text(path));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void Cancel_stops_a_merge_to_one_file()
    {
        using var cancel = new CancellationTokenSource();
        var path = Path.Combine(folder, "cancelled.docx");
        var seen = new Stop(cancel);
        Assert.ThrowsAny<OperationCanceledException>(() => MergeOutput.OneFile(Template(), People(), path, seen, cancel.Token));
        Assert.Equal(1, seen.Count);
        Assert.False(File.Exists(path));
    }

    sealed class Stop(CancellationTokenSource cancel) : IProgress<int>
    {
        public int Count;
        public void Report(int value) { Count++; cancel.Cancel(); }
    }

    [Fact]
    public void File_per_record_as_pdf()
    {
        MergeOutput.FilePerRecord(Template(), People(), folder, "{City}", ".pdf");
        Assert.True(Woord.Pdf.PdfToDocumentConverter.IsPdf(Path.Combine(folder, "Delft.pdf")));
    }

    [Theory]
    [InlineData(@"..\..\evil", ".._.._evil")]
    [InlineData("a/b:c*", "a_b_c_")]
    [InlineData("CON", "_CON")]
    [InlineData("", "Record 1")]
    [InlineData("...", "Record 1")]
    public void File_names_stay_inside_the_folder(string value, string expected)
    {
        var t = new DataTable();
        t.Columns.Add("Name");
        t.Rows.Add(value);
        var name = MergeOutput.FileName("{Name}", t.Rows[0], 0);
        Assert.Equal(expected.Trim('.'), name);
        Assert.Equal(folder, Path.GetDirectoryName(Path.GetFullPath(Path.Combine(folder, name + ".docx"))));
    }

    [Fact]
    public void Windows_that_save_settings_at_the_same_time_keep_each_others()
    {
        var path = Path.Combine(folder, "settings.json");
        Parallel.For(0, 40, i => AppSettings.Update(s => s.AiProfiles.Add(new() { Model = $"{i}" }), path));
        Assert.Equal(40, AppSettings.Load(path).AiProfiles.Count);
        Assert.Equal([path], Directory.GetFiles(folder));
    }

    [Fact]
    public async Task A_window_that_starts_does_not_stop_another_from_saving()
    {
        var path = Path.Combine(folder, "settings.json");
        new AppSettings().Save(path);
        using var stop = new CancellationTokenSource();
        var readers = Enumerable.Range(0, 4).Select(_ => Task.Run(() => { while (!stop.IsCancellationRequested) Assert.Null(AppSettings.Load(path).Problem); })).ToArray();
        for (var i = 0; i < 200; i++) AppSettings.Update(s => s.Skin = $"{i}", path);
        stop.Cancel();
        await Task.WhenAll(readers);
        Assert.Equal("199", AppSettings.Load(path).Skin);
        Assert.Equal([path], Directory.GetFiles(folder));
    }

    [Fact]
    public void A_settings_file_that_may_not_be_written_leaves_no_copy()
    {
        var path = Path.Combine(folder, "settings.json");
        new AppSettings { Skin = "mine" }.Save(path);
        File.SetAttributes(path, FileAttributes.ReadOnly);
        try
        {
            Assert.Throws<UnauthorizedAccessException>(() => AppSettings.Update(s => s.Skin = "x", path));
            Assert.Equal([path], Directory.GetFiles(folder)); // it would hold the keys as well
        }
        finally { File.SetAttributes(path, FileAttributes.Normal); }
    }

    [Fact]
    public void Settings_that_cannot_be_read_are_not_replaced()
    {
        var path = Path.Combine(folder, "settings.json");
        new AppSettings { Skin = "mine" }.Save(path);
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Delete)) // the lock of a backup program: replacing would work
        {
            Assert.NotNull(AppSettings.Load(path).Problem);
            Assert.Throws<IOException>(() => AppSettings.Update(s => s.SkinPalette = "x", path));
        }
        Assert.Equal(("mine", null), (AppSettings.Load(path).Skin, AppSettings.Load(path).Problem));
    }

    [Fact]
    public void Settings_survive_a_round_trip_and_a_damaged_file_is_kept()
    {
        var path = Path.Combine(folder, "settings.json");
        new AppSettings { MergeSource = new() { Kind = SourceKind.PostgreSql, ConnectionString = "Host=x", Delimiter = '\t' } }.Save(path);
        Assert.Equal(new MergeSource { Kind = SourceKind.PostgreSql, ConnectionString = "Host=x", Delimiter = '\t' }, AppSettings.Load(path).MergeSource);

        File.WriteAllText(path, "{ not json");
        Assert.Equal(new MergeSource(), AppSettings.Load(path).MergeSource);
        Assert.Equal("{ not json", File.ReadAllText(path + ".damaged"));
    }
}
