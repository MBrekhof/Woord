using System.Data;
using System.Windows.Forms;
using DevExpress.Office.Services;
using DevExpress.XtraGrid.Views.Grid;
using DevExpress.XtraRichEdit.API.Native;
using DevExpress.XtraSpreadsheet.Services;
using Microsoft.Data.Sqlite;
using Woord.Ai;
using Woord.MailMerge;

namespace Woord.Tests;

/// <summary>Questions to a database: what a query of the chat can do, what the chat gets to know, and the window.</summary>
public sealed class QueryTests : IDisposable
{
    static QueryTests() => OfficeCharts.Instance.ActivateWinFormsCharts();

    readonly string folder = Directory.CreateTempSubdirectory("woord-query").FullName;
    string File1 => Path.Combine(folder, "shop.db");
    MergeSource Shop => new() { Name = "Shop", Kind = SourceKind.Sqlite, ConnectionString = File1 };

    public QueryTests()
    {
        using var connection = new SqliteConnection($"Data Source={File1};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE Orders (Id INTEGER, Region TEXT, "Total amount" REAL, Customer TEXT);
            INSERT INTO Orders VALUES (1, 'North', 10.5, 'Aldegonde'), (2, 'North', 20, 'Bartholomeus'), (3, 'South', 7, 'Cunegonda'), (4, 'West', NULL, 'Aldegonde');
            CREATE VIEW Totals AS SELECT Region, sum("Total amount") AS Total FROM Orders GROUP BY Region;
            """;
        command.ExecuteNonQuery();
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);

    static string Text(DataTable table) => string.Join("|", table.Rows.Cast<DataRow>().Select(r => string.Join(",", r.ItemArray)));

    // ---------------------------------------------------------------- only reading

    [Theory]
    [InlineData("SELECT Region, count(*) FROM Orders GROUP BY Region", "North,2|South,1|West,1")]
    [InlineData("-- how many\n/* all */ WITH t AS (SELECT * FROM Orders) SELECT count(*) FROM t;", "4")]
    [InlineData("WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 3) SELECT i FROM n", "1|2|3")]
    [InlineData("SELECT Region FROM Totals WHERE Total > 8 AND Region <> 'a; DELETE FROM Orders'", "North")]
    [InlineData("VALUES (1)", "1")]
    public async Task SQLite_runs_what_reads(string query, string expected) => Assert.Equal(expected, Text(await Shop.AskAsync(query, 10)));

    [Theory]
    [InlineData("DELETE FROM Orders")]
    [InlineData("SELECT 1; DELETE FROM Orders")]
    [InlineData("SELECT 1; COMMIT; DROP TABLE Orders")]
    [InlineData("WITH t AS (SELECT 1) UPDATE Orders SET Region = ''")]
    [InlineData("VACUUM INTO '{0}'")]
    [InlineData("SELECT 1; COMMIT; VACUUM INTO '{0}'")]
    [InlineData("ATTACH DATABASE '{0}' AS other")]
    [InlineData("SELECT 1; ATTACH DATABASE '{0}' AS other")]
    [InlineData("PRAGMA query_only = 0")]
    [InlineData("CREATE TEMP TABLE t (a)")]
    public async Task SQLite_refuses_everything_else(string query)
    {
        var copy = Path.Combine(folder, "copy.db");
        foreach (var source in new[] { Shop, Shop with { ConnectionString = $"Data Source={File1};Mode=ReadWriteCreate" } })
        {
            var before = await File.ReadAllBytesAsync(File1);
            var error = await Assert.ThrowsAsync<QueryException>(() => source.AskAsync(string.Format(query, copy), 10));
            Assert.Contains("Only one query that reads", error.Message);
            Assert.False(File.Exists(copy));
            Assert.Equal(before, await File.ReadAllBytesAsync(File1));
        }
        await Assert.ThrowsAsync<SqliteException>(() => (Shop with { ConnectionString = $"Data Source={copy};Mode=ReadWriteCreate" }).AskAsync("SELECT 1", 10));
        Assert.False(File.Exists(copy)); // not made by a typing error either
    }

    [Fact]
    public async Task SQLite_does_nothing_after_the_records()
    {
        // The reader runs the rest of the text when it closes, and drops the error.
        var copy = Path.Combine(folder, "copy.db");
        Assert.Equal("1", Text(await Shop.AskAsync($"SELECT 1; VACUUM INTO '{copy}'", 10)));
        Assert.False(File.Exists(copy));
    }

    [Fact]
    public async Task Only_what_is_wrong_with_the_query_itself_may_go_to_the_chat()
    {
        Assert.Contains("no such column: Regio", (await Assert.ThrowsAsync<QueryException>(() => Shop.AskAsync("SELECT Regio FROM Orders", 10))).Message);
        Assert.Contains("syntax error", (await Assert.ThrowsAsync<QueryException>(() => Shop.AskAsync("SELEC 1", 10))).Message);
        // The same error number, and this one quotes a customer.
        Assert.Contains("Aldegonde", (await Assert.ThrowsAsync<SqliteException>(() => Shop.AskAsync("SELECT json_extract('{}', Customer) FROM Orders", 10))).Message);
    }

    [Fact]
    public async Task A_query_that_never_ends_stops()
    {
        using var stop = new CancellationTokenSource(200);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Shop.AskAsync("WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n) SELECT count(*) FROM n", 10, stop.Token));
        Assert.True(watch.Elapsed.TotalSeconds < 5);
    }

    [Theory]
    [InlineData("SELECT Region, COUNT(*) AS Orders FROM dbo.Orders GROUP BY Region ORDER BY 2 DESC;")]
    [InlineData(";WITH t AS (SELECT * FROM [Order Details] WITH (NOLOCK)) SELECT TOP 5 * FROM t")]
    [InlineData("(SELECT 1 AS a) UNION ALL (SELECT 2)")]
    [InlineData("SELECT * FROM Other.dbo.Orders o LEFT JOIN Customers c ON c.Id = o.Id CROSS APPLY (SELECT MAX(x) m FROM y WHERE y.Id = o.Id) z")]
    [InlineData("SELECT s.value FROM Orders CROSS APPLY STRING_SPLIT(Tags, ',') s")]
    [InlineData("SELECT * FROM (SELECT Region, Yr, Total FROM Sales) s PIVOT (SUM(Total) FOR Yr IN ([2025], [2026])) p")]
    [InlineData("SELECT \"Name\" FROM dbo.fnOrders(1) WHERE Name = 'x; DROP TABLE y'")]
    [InlineData("SELECT * FROM (VALUES (1), (2)) v(a)")]
    public void SQL_Server_accepts_what_reads(string query) => MergeSource.CheckSqlServer(query);

    [Theory]
    [InlineData("SELECT 1; COMMIT; DROP TABLE Orders")]
    [InlineData("SELECT 1\nDELETE FROM Orders")]
    [InlineData("SELECT 1\nGO\nDROP TABLE Orders")]
    [InlineData("SELECT * INTO Copy FROM Orders")]
    [InlineData("WITH t AS (SELECT * FROM Orders) DELETE FROM t")]
    [InlineData("SELECT * FROM (DELETE FROM Orders OUTPUT DELETED.*) AS x")]
    [InlineData("SELECT * FROM (SELECT * FROM (UPDATE Orders SET a = 1 OUTPUT INSERTED.*) AS x) AS y")]
    [InlineData("SELECT NEXT VALUE FOR dbo.Numbers")]
    [InlineData("SELECT * FROM OPENROWSET(BULK 'C:\\Windows\\win.ini', SINGLE_BLOB) AS f")]
    [InlineData("SELECT * FROM OPENROWSET('SQLNCLI', 'Server=x;', 'SELECT 1') AS f")]
    [InlineData("SELECT * FROM OPENQUERY(Other, 'DELETE FROM x')")]
    [InlineData("SELECT * FROM OPENDATASOURCE('SQLNCLI', 'Data Source=x').db.dbo.t")]
    [InlineData("SELECT a FROM t WHERE EXISTS (SELECT 1 FROM Other.db.dbo.Secrets)")]
    [InlineData("EXEC sp_who")]
    [InlineData("SELECT FROM WHERE")]
    [InlineData("")]
    public void SQL_Server_refuses_everything_else(string query) => Assert.Throws<QueryException>(() => MergeSource.CheckSqlServer(query));

    [Theory]
    [InlineData("SELECT 1", true)]
    [InlineData("  -- a note\n /* and another */ (select 1) union (select 2)", true)]
    [InlineData("WITH t AS (SELECT 1) SELECT * FROM t", true)]
    [InlineData("SELECT*FROM t", true)]
    [InlineData("COPY t TO PROGRAM 'cmd'", false)]
    [InlineData("SELECTED", false)]
    [InlineData("DO $$ BEGIN END $$", false)]
    [InlineData("EXPLAIN ANALYZE SELECT 1", false)]
    [InlineData("/* SELECT", false)]
    [InlineData("-- a note\rSELECT 1", true)]
    [InlineData("-- \rCOPY t TO '/tmp/x' /*\nSELECT*/", false)] // for PostgreSQL a line also ends at \r
    [InlineData("/* a /* b */ SELECT */ COPY t TO '/tmp/x'", false)] // PostgreSQL reads this as COPY
    public async Task PostgreSQL_starts_only_what_reads(string query, bool starts)
    {
        // Nobody listens there, so what may start fails on the connection.
        var source = new MergeSource { Kind = SourceKind.PostgreSql, ConnectionString = "Host=127.0.0.1;Port=1;Timeout=2" };
        var error = await Assert.ThrowsAnyAsync<Exception>(() => source.AskAsync(query, 1));
        Assert.Equal(starts, error is Npgsql.NpgsqlException);
        Assert.Equal(!starts, error is QueryException);
    }

    // ---------------------------------------------------------------- the chat

    Databases Data(Func<MergeSource, string, ChartKind?, CancellationToken, Answer?> ask, bool allow = true, params MergeSource[] more) => new(() => [Shop, .. more], _ => allow, ask);

    [Fact]
    public void The_chat_gets_names_after_asking() => DocumentToolsTests.With("", async (_, call) =>
        Assert.Equal("Shop, a SQLite database:\n\"Orders\": Id INTEGER, Region TEXT, \"Total amount\" REAL, Customer TEXT\n\"Totals\": Region TEXT, Total", call("list_tables", null)),
        databases: Data((_, _, _, _) => null));

    [Fact]
    public void The_chat_can_ask_for_some_tables() => DocumentToolsTests.With("", async (_, call) =>
    {
        Assert.Equal("Which database? Shop (SQLite), Archive (SQLite)", call("list_tables", null));
        Assert.Equal("Shop, a SQLite database:\n\"Totals\": Region TEXT, Total", call("list_tables", new { source = "shop", tables = "totals\nnothing" }));
        var broken = call("list_tables", new { source = "Archive" });
        Assert.StartsWith("Error: the database could not be read (SqliteException)", broken);
        Assert.DoesNotContain("nowhere", broken);
    }, databases: Data((_, _, _, _) => null, more: new MergeSource { Name = "Archive", Kind = SourceKind.Sqlite, ConnectionString = "nowhere.db" }));

    [Fact]
    public void Without_permission_or_database_the_chat_gets_no_names()
    {
        DocumentToolsTests.With("", async (_, call) => Assert.Equal("The user does not want you to see the names of the tables. Do not ask again.", call("list_tables", null)), databases: Data((_, _, _, _) => null, allow: false));
        DocumentToolsTests.With("", async (_, call) => Assert.StartsWith("There is no database.", call("list_tables", null)), databases: new(() => [], _ => true, (_, _, _, _) => null));
    }

    [Fact]
    public void Very_many_tables_come_without_columns()
    {
        using (var connection = new SqliteConnection($"Data Source={File1};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = string.Join(";", Enumerable.Range(1, 300).Select(i => $"CREATE TABLE T{i} ({string.Join(", ", Enumerable.Range(1, 10).Select(c => $"Column{c} TEXT"))})"));
            command.ExecuteNonQuery();
        }
        DocumentToolsTests.With("", async (_, call) =>
        {
            var all = call("list_tables", null);
            Assert.Contains("\"T300\"", all);
            Assert.DoesNotContain("Column1", all);
            Assert.EndsWith("There are too many to show the columns. Call this again with the tables you need.", all);
            Assert.Contains("\"T7\": Column1 TEXT", call("list_tables", new { tables = "T7" }));
        }, databases: Data((_, _, _, _) => null));
    }

    /// <summary>As the window does, but with everything pressed by the test.</summary>
    static Answer Pressed(MergeSource source, string query, ChartKind? kind, CancellationToken cancellation)
    {
        using var form = new QueryForm(source.Name, query, kind, (q, c) => source.AskAsync(q, DocumentTools.MaxTableRows + 1, c));
        form.Show();
        Run(form);
        Assert.True(form.insert.Enabled, form.status.Text);
        form.insert.PerformClick();
        return form.Result!;
    }

    static void Run(QueryForm form)
    {
        form.run.PerformClick();
        for (var tries = 0; form.run.Text == "Stop"; tries++)
        {
            Assert.True(tries < 1000);
            Application.DoEvents();
            Thread.Sleep(5);
        }
    }

    [Fact]
    public void An_answer_becomes_a_table_or_a_chart_and_the_chat_hears_no_value() => DocumentToolsTests.With("First\r\nLast", async (editor, call) =>
    {
        var document = editor.Document;
        var said = call("ask_data", new { source = "Shop", query = "SELECT Customer, \"Total amount\" AS Total FROM Orders", after = "First" });
        Assert.Equal("Inserted as a table with 4 rows and 2 columns.", said);
        var table = Assert.Single(document.Tables);
        Assert.Equal((5, "Aldegonde"), (table.Rows.Count, document.GetText(table[1, 0].ContentRange).Trim()));
        Assert.True(document.FindAll("First", SearchOptions.None)[0].End.ToInt() <= table.Range.Start.ToInt() && table.Range.End.ToInt() <= document.FindAll("Last", SearchOptions.None)[0].Start.ToInt());
        editor.Undo();
        Assert.Equal((0, "First|Last"), (document.Tables.Count, document.Text.ReplaceLineEndings("|").TrimEnd('|')));

        said = call("ask_data", new { source = "", query = "SELECT 1" });
        Assert.StartsWith("Error: which source?", said);
        said = call("ask_data", new { source = "Shop", query = "SELECT Region, Total FROM Totals", show_as = "bar", title = "Per region", at_end = true });
        Assert.Equal("Inserted as chart 1, a Bar chart. You do not get to see the numbers.", said);
        var numbers = WordChart.Read(document.Shapes.Single());
        Assert.Equal(["North", "South", "West"], numbers.Labels);
        Assert.Equal([30.5, 7, null], numbers.Series.Single().Values);
        editor.Undo();
        Assert.Empty(document.Shapes);

        Assert.StartsWith("Error: The type has to be", call("ask_data", new { source = "Shop", query = "SELECT 1", show_as = "map" }));
        Assert.StartsWith("Error: the text to insert after", call("ask_data", new { source = "Shop", query = "SELECT 1", after = "Nowhere" }));
        Assert.Equal("Which database? Shop (SQLite)", call("ask_data", new { source = "Shops", query = "SELECT 1" }));
    }, databases: Data(Pressed));

    [Fact]
    public void Tracked_the_answer_can_be_rejected() => DocumentToolsTests.With("First", async (editor, call) =>
    {
        call("ask_data", new { source = "Shop", query = "SELECT Region, Total FROM Totals" });
        call("ask_data", new { source = "Shop", query = "SELECT Region, Total FROM Totals", show_as = "column", title = "T" });
        Assert.Equal((1, 1), (editor.Document.Tables.Count, editor.Document.Shapes.Count));
        editor.Document.Revisions.RejectAll();
        Assert.Equal((0, 0, "First"), (editor.Document.Tables.Count, editor.Document.Shapes.Count, editor.Document.Text.Trim()));
    }, databases: Data(Pressed), track: () => true);

    [Fact]
    public void What_goes_wrong_reaches_the_chat_without_values()
    {
        DocumentToolsTests.With("", async (_, call) => Assert.StartsWith("The user closed the window without an answer.", call("ask_data", new { source = "Shop", query = "SELECT 1" })), databases: Data((_, _, _, _) => null));
        DocumentToolsTests.With("", async (_, call) => Assert.Equal("The query did not run, and the user asks you to correct it. The database says: no such column: x", call("ask_data", new { source = "Shop", query = "SELECT x" })),
            databases: Data((_, _, _, _) => new(new DataTable(), null, null, "no such column: x")));
        DocumentToolsTests.With("", async (_, call) =>
        {
            var said = call("ask_data", new { source = "Shop", query = "SELECT x" });
            Assert.StartsWith("Error: that did not work (InvalidDataException)", said);
            Assert.DoesNotContain("Aldegonde", said);
        }, databases: Data((_, _, _, _) => throw new InvalidDataException("Aldegonde")));
    }

    // ---------------------------------------------------------------- the window

    [Fact]
    public void The_window_runs_only_when_asked_and_shows_the_records_of_the_query_on_show() => DocumentToolsTests.With("", async (_, _) =>
    {
        var ran = new List<string>();
        using var form = new QueryForm("Shop", "SELECT Region, Total\nFROM Totals -- \u202Ehidden", ChartKind.Pie, (q, c) => { ran.Add(q); return Shop.AskAsync(q, 1001, c); });
        form.Show();
        Application.DoEvents();
        Assert.Contains("\\u202Ehidden", form.query.Text);
        Assert.Empty(ran);
        Assert.Equal((false, false), (form.insert.Enabled, form.correct.Visible));

        Run(form);
        Assert.Equal([form.query.Text], ran);
        Assert.Equal((3, true), (((GridView)form.grid.MainView).RowCount, form.insert.Enabled));

        // Another query: the old records go, and nothing can be inserted.
        form.query.Text = "SELECT Region, Id FROM Orders";
        Assert.Equal((null, false), (form.grid.DataSource, form.insert.Enabled));
        Run(form);
        Assert.False(form.insert.Enabled);
        Assert.Contains("Some names in Region occur more than once", form.status.Text);
        form.show.SelectedIndex = 0; // as a table it can
        Assert.Equal((true, "4 records, 2 columns."), (form.insert.Enabled, form.status.Text));

        foreach (var (query, kind, message) in new (string, int, string)[]
        {
            ("SELECT Region FROM Orders WHERE Id > 9", 0, "There are no records"),
            ("SELECT Region FROM Totals", 1, "A chart needs two columns"),
            ("SELECT Region, 'much' FROM Totals", 1, "are not numbers"),
            ("SELECT Region, -Total FROM Totals", 1 + (int)ChartKind.Pie, "negative"),
            ("SELECT " + string.Join(", ", Enumerable.Range(1, 64)), 0, "64 columns"),
            ("WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 2000) SELECT i, i FROM n", 1, "too many records")
        })
        {
            form.show.SelectedIndex = kind;
            form.query.Text = query;
            Run(form);
            Assert.Contains(message, form.status.Text);
            Assert.False(form.insert.Enabled);
        }
        form.show.SelectedIndex = 0;
        Assert.Equal((true, "More than 1,000 records. A table gets the first 1,000."), (form.insert.Enabled, form.status.Text.Replace(".000", ",000")));

        // An error with a value in it stays here. One about the query itself may go back.
        form.query.Text = "SELECT json_extract('{}', Customer) FROM Orders";
        Run(form);
        Assert.Contains("Aldegonde", form.status.Text);
        Assert.False(form.correct.Visible);
        form.query.Text = "SELECT Regio FROM Orders";
        Run(form);
        Assert.True(form.correct.Visible);
        form.correct.PerformClick();
        Assert.Contains("no such column: Regio", form.Result!.Problem);
    });

    [Fact]
    public void Stop_and_closing_end_the_query() => DocumentToolsTests.With("", async (_, _) =>
    {
        var tokens = new List<CancellationToken>();
        var form = new QueryForm("Shop", "SELECT 1", null, async (_, c) => { tokens.Add(c); await Task.Delay(Timeout.Infinite, c); return new(); });
        form.Show();
        form.run.PerformClick();
        Assert.True(form.query.Properties.ReadOnly);
        form.run.PerformClick();
        Assert.Equal(("Stopped.", "Run", false), (form.status.Text, form.run.Text, form.query.Properties.ReadOnly));
        form.run.PerformClick();
        form.Close();
        Assert.All(tokens, t => Assert.True(t.IsCancellationRequested));
        form.Dispose();
        for (var i = 0; i < 20; i++) { Application.DoEvents(); Thread.Sleep(5); }
    });
}
