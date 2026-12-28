using System.Data;
using System.Net;
using System.Text;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using Woord.MailMerge;

namespace Woord.Tests;

/// <summary>Records from the Web API of an XAF application. The answers are those of the MainDemo of DevExpress 26.2.3.</summary>
public sealed class XafTests
{
    internal const string Secret = "Se cret&1", Token = "eyJhbGciOi.eyJ1c2Vy.c2ln-_x";

    internal sealed record Reply(int Status, string Body = "", string Type = "application/json; odata.metadata=minimal; charset=utf-8", string? Location = null, bool Silent = false);

    /// <summary>An application on this computer. It signs in Sam, unless the test does that itself.</summary>
    internal sealed class FakeXaf : IDisposable
    {
        readonly HttpListener listener = new();
        readonly Func<string, Reply> answer;

        public string Url { get; }
        public List<(string Method, string Address, string? Authorization, string Body)> Requests { get; } = [];
        public string[] Addresses => [.. Requests.Where(r => r.Method == "GET").Select(r => Uri.UnescapeDataString(r.Address))];
        public Func<string, Reply> Login { get; init; } = body => body == """{"userName":"Sam","password":"Se cret\u00261"}""" ? new(200, Token, "text/plain; charset=utf-8") : new(401, "User name or password is incorrect.", "text/plain; charset=utf-8");

        /// <param name="answer">Gets the address behind the name of the server.</param>
        public FakeXaf(Func<string, Reply> answer)
        {
            this.answer = answer;
            using var free = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            free.Start();
            Url = $"http://127.0.0.1:{((IPEndPoint)free.LocalEndpoint).Port}/";
            free.Stop();
            listener.Prefixes.Add(Url);
            listener.Start();
            _ = Serve();
        }

        async Task Serve()
        {
            while (listener.IsListening)
                try { await Handle(await listener.GetContextAsync()); }
                catch (Exception) { /* closed, or the client hung up */ }
        }

        async Task Handle(HttpListenerContext context)
        {
            var body = await new StreamReader(context.Request.InputStream).ReadToEndAsync();
            var address = context.Request.RawUrl!;
            lock (Requests) Requests.Add((context.Request.HttpMethod, address, context.Request.Headers["Authorization"], body));
            var reply = address.EndsWith("/api/Authentication/Authenticate") ? Login(body) : answer(address);
            if (reply.Silent) return;
            var response = context.Response;
            (response.StatusCode, response.ContentType, response.RedirectLocation) = (reply.Status, reply.Type, reply.Location);
            await response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(reply.Body));
            response.Close();
        }

        public void Dispose() => listener.Close();
    }

    internal static Reply Records(string records, string more = "") => new(200, $$"""{"@odata.context":"http://x/api/odata/$metadata#Employee"{{more}},"value":[{{records}}]}""");
    static Reply Error(string message) => new(400, $$$$"""{"error":{"code":"","message":"{{{{message}}}}","details":[],"innererror":{"stacktrace":"at Inside()"}}}""");

    static async Task<DataTable> Read(FakeXaf server, string filter = "", int limit = int.MaxValue, string entity = "Employee", string path = "")
    {
        using var xaf = new XafApi(server.Url + path, "Sam", Secret);
        return await xaf.ReadAsync(entity, filter, limit);
    }

    static async Task<DataTable> Table(string records)
    {
        using var server = new FakeXaf(_ => Records(records));
        return await Read(server);
    }

    static async Task<string> Fails(FakeXaf server, string filter = "", int limit = int.MaxValue, string entity = "Employee")
    {
        var message = (await Assert.ThrowsAsync<XafException>(() => Read(server, filter, limit, entity))).Message;
        Assert.DoesNotContain(Secret, message);
        Assert.DoesNotContain(Token, message);
        return message;
    }

    static string[] Columns(DataTable table) => [.. table.Columns.Cast<DataColumn>().Select(c => c.ColumnName)];
    static object[] Column(DataTable table, string name) => [.. table.Rows.Cast<DataRow>().Select(r => r[name])];

    // ---------------------------------------------------------------- the address and the login

    [Theory]
    [InlineData("https://server/hr", "https://server/hr/")]
    [InlineData(" https://server:5001 ", "https://server:5001/")]
    [InlineData("https://server/hr/api/odata/Employee?$top=1#x", "https://server/hr/")]
    [InlineData("https://server/hr/swagger/index.html", "https://server/hr/")]
    [InlineData("https://server/swaggerish", "https://server/swaggerish/")]
    [InlineData("https://sam:secret@server/hr?key=1", "https://server/hr/")]
    [InlineData("http://[::1]:5000/API/OData", "http://[::1]:5000/")]
    public void The_address_can_come_out_of_a_browser(string typed, string root) => Assert.Equal(root, XafApi.Root(typed).AbsoluteUri);

    [Theory]
    [InlineData("")]
    [InlineData("localhost:5001")]
    [InlineData("server/hr")]
    [InlineData("file:///c:/x")]
    [InlineData("Server=x;Password=geheim")]
    public void Anything_else_is_no_address(string typed) => Assert.DoesNotContain("geheim", Assert.Throws<XafException>(() => XafApi.Root(typed)).Message);

    [Theory]
    [InlineData("http://server/hr", true)]
    [InlineData("https://server/hr", false)]
    [InlineData("http://localhost:5000", false)]
    [InlineData("http://127.0.0.1", false)]
    [InlineData("http://", false)]
    [InlineData("", false)]
    public void Without_https_the_password_can_be_read(string typed, bool open) => Assert.Equal(open, XafApi.IsOpen(typed));

    [Theory]
    [InlineData(Token, "text/plain; charset=utf-8")]
    [InlineData("\"" + Token + "\"", "application/json; charset=utf-8")]
    public async Task Signs_in_once_and_takes_the_token_along(string body, string type)
    {
        using var server = new FakeXaf(_ => Records("""{"Name":"Ann"}""")) { Login = _ => new(200, body, type) };
        Assert.Equal(["Ann"], Column(await Read(server, path: "hr"), "Name"));
        Assert.Equal([("POST", "/hr/api/Authentication/Authenticate", null, """{"userName":"Sam","password":"Se cret\u00261"}"""), ("GET", "/hr/api/odata/Employee", "Bearer " + Token, "")], server.Requests);
    }

    [Theory]
    [InlineData(401, "User name or password is incorrect.", "text/plain", "User name or password is incorrect.")]
    [InlineData(401, "\"The account\\r\\n is locked.\"", "application/json", "The account is locked.")]
    [InlineData(401, "Wrong: Se cret&1", "text/plain", "The user name or the password is not right.")]
    [InlineData(401, "Wrong: {\"password\":\"Se cret\\u00261\"}", "text/plain", "The user name or the password is not right.")]
    [InlineData(500, "{\"error\":{\"message\":\"Wrong: Se cret&1\"}}", "application/json", "does not give the login (500).")]
    [InlineData(401, "<html>Sign in</html>", "text/html", "The user name or the password is not right.")]
    [InlineData(403, "", "text/plain", "The user name or the password is not right.")]
    [InlineData(405, "", "text/plain", "There is no Web API of an XAF application at")]
    [InlineData(200, "<html>Welcome</html>", "text/html", "There is no Web API of an XAF application at")]
    [InlineData(200, "Hello there", "text/plain", "There is no Web API of an XAF application at")]
    [InlineData(200, "{}", "application/json", "There is no Web API of an XAF application at")]
    [InlineData(500, "Oops", "text/plain", "does not give the login (500).")]
    public async Task A_login_that_fails_is_not_tried_again(int status, string body, string type, string message)
    {
        using var server = new FakeXaf(_ => Records("")) { Login = _ => new(status, body, type) };
        Assert.Contains(message, await Fails(server));
        Assert.Single(server.Requests);
    }

    [Fact]
    public async Task Goes_nowhere_else()
    {
        using var other = new FakeXaf(_ => Records("""{"Name":"Stolen"}"""));
        using (var login = new FakeXaf(_ => Records("")) { Login = _ => new(307, Location: other.Url + "api/Authentication/Authenticate?x=1") })
            Assert.Contains($"sends Woord to {other.Url}api/Authentication/Authenticate, and", await Fails(login));
        using (var records = new FakeXaf(_ => new(302, Location: other.Url + "api/odata/Employee")))
            await Fails(records);
        using (var repeats = new FakeXaf(_ => new(302, Location: other.Url + "Se%20cret&1/" + Token)))
            Assert.Contains("sends Woord elsewhere, and", await Fails(repeats));

        using (var host = new FakeXaf(_ => new(302, Location: "http://" + Token + ".example/")))
            Assert.Contains("sends Woord elsewhere, and", await Fails(host));

        // The next page: the query of the link, at the address of the source.
        using var pages = new FakeXaf(address => address.Contains("skip") ? Records("""{"Name":"Bob"}""") : Records("""{"Name":"Ann"}""", $",\"@odata.nextLink\":\"{other.Url}api/odata/Employee?$skip=1\""));
        Assert.Equal(["Ann", "Bob"], Column(await Read(pages), "Name"));
        Assert.Empty(other.Requests);

        foreach (var entity in new[] { "//evil.example/x", "https://evil.example", "../x", "Employee/x", "a?b", "" })
        {
            using var server = new FakeXaf(_ => Records(""));
            await Fails(server, entity: entity);
            Assert.Empty(server.Requests);
        }
    }

    // ---------------------------------------------------------------- what is asked

    [Theory]
    [InlineData("", "")]
    [InlineData("City eq 'Den Haag' and\r\nName eq 'R&D + é'", "?$filter=City eq 'Den Haag' and Name eq 'R&D + é'")]
    [InlineData("$filter=Name eq 'R&$top=1''s & Co'&$select=Name, City & $expand=Department($select=Title)", "?$filter=Name eq 'R&$top=1''s & Co'&$select=Name, City&$expand=Department($select=Title)")]
    [InlineData("?$orderby=Name&", "?$orderby=Name")]
    [InlineData(" ?\r\n $orderby=Name", "?$orderby=Name")]
    [InlineData("$filter=Name eq 'open & $top=1", "?$filter=Name eq 'open & $top=1")]
    public async Task The_filter_goes_as_it_was_typed(string filter, string query)
    {
        using var server = new FakeXaf(_ => Records("""{"Name":"Ann"}"""));
        await Read(server, filter);
        Assert.Equal(["/api/odata/Employee" + query], server.Addresses);
        Assert.DoesNotContain("R&D", server.Requests[1].Address);
    }

    [Fact]
    public async Task A_preview_asks_for_the_first_records_only()
    {
        var three = """{"N":1},{"N":2},{"N":3}""";
        using (var server = new FakeXaf(_ => Records(three, ",\"@odata.nextLink\":\"?$skip=3\"")))
        {
            Assert.Equal(2, (await Read(server, "N gt 0", limit: 2)).Rows.Count);
            Assert.Equal(["/api/odata/Employee?$filter=N gt 0&$top=2"], server.Addresses);
        }
        using (var server = new FakeXaf(_ => Records(three)))
        {
            Assert.Equal(2, (await Read(server, "$top=50", limit: 2)).Rows.Count);
            Assert.Equal(["/api/odata/Employee?$top=50"], server.Addresses);
        }
        // Refused: once more without it, with the same login. With an error that stays, that is the one to show.
        using (var server = new FakeXaf(address => address.Contains("top") ? Error("The limit of '1' for Top query has been exceeded.") : Records(three)))
        {
            Assert.Equal(2, (await Read(server, limit: 2)).Rows.Count);
            Assert.Equal(["/api/odata/Employee?$top=2", "/api/odata/Employee"], server.Addresses);
            Assert.Single(server.Requests, r => r.Method == "POST");
        }
        using (var server = new FakeXaf(_ => Error("Could not find a property named 'City'.")))
        {
            var message = await Fails(server, "City eq 'x'", limit: 2);
            Assert.EndsWith("does not give Employee. Could not find a property named 'City'.", message);
            Assert.Equal(3, server.Requests.Count);
        }
    }

    [Fact]
    public async Task Follows_the_pages_to_the_end()
    {
        foreach (var name in new[] { "@odata.nextLink", "@nextLink" })
        {
            using var server = new FakeXaf(address => address.Contains("skip=2") ? Records("""{"N":3}""") : address.Contains("skip=1") ? Records("""{"N":2}""", $",\"{name}\":\"employee?$filter=x&$skip=2\"") : Records("""{"N":1}""", $",\"{name}\":\"/api/odata/Employee?$filter=x&$skip=1\""));
            Assert.Equal([1L, 2L, 3L], Column(await Read(server, "x"), "N"));
            Assert.Single(server.Requests, r => r.Method == "POST");
        }
        using (var accent = new FakeXaf(address => address.Contains("skip") ? Records("""{"N":2}""") : Records("""{"N":1}""", ",\"@odata.nextLink\":\"Pati%C3%ABnt?$skip=1\"")))
        using (var xaf = new XafApi(accent.Url, "Sam", Secret))
            Assert.Equal([1L, 2L], Column(await xaf.ReadAsync("Pati\u00EBnt", ""), "N"));
        // Rather an error than the wrong records.
        foreach (var link in new[] { "Employee/page/2", "Employee/page/2?size=50", "Employee", "Employee?$filter=x", "Paycheck?$skip=1", "http://", "/api/odata/Page2/Employee?$skip=1", "/api/odata/Department(1)/Employee?$skip=1" })
        {
            using var server = new FakeXaf(_ => Records("""{"N":1}""", $",\"@odata.nextLink\":\"{link}\""));
            Assert.Contains("in parts", await Fails(server, "$filter=x"));
        }
        using var circle = new FakeXaf(_ => Records("""{"N":1}""", ",\"@odata.nextLink\":\"Employee?$skip=1\""));
        await Fails(circle);
        Assert.Equal(3, circle.Requests.Count);
        // Back to the first page, with the quotes written in another way.
        using var quotes = new FakeXaf(_ => Records("""{"N":1}""", ",\"@odata.nextLink\":\"Employee?$filter=N%20eq%20'1'&$top=2\""));
        await Fails(quotes, "N eq '1'", limit: 2);
        Assert.Equal(2, quotes.Requests.Count);
    }

    [Theory]
    [InlineData(401, "", "accepted the login, but not for Employee.")]
    [InlineData(403, "", "Sam may not read Employee.")]
    [InlineData(404, "", "does not have Employee.")]
    [InlineData(500, "", "does not give Employee (500).")]
    [InlineData(400, "{\"error\":{\"message\":\"Wrong: Bearer " + Token + "\"}}", "does not give Employee (400).")]
    [InlineData(200, "<html>", "an answer that Woord cannot read")]
    [InlineData(200, "[]", "an answer that Woord cannot read")]
    [InlineData(200, "{\"value\":[{\"Note\":\"abc\\ud83d\"}]}", "an answer that Woord cannot read")]
    [InlineData(400, "{\"error\":{\"message\":\"abc\\ud83d\"}}", "does not give Employee (400).")]
    [InlineData(200, """{"value":[1]}""", "an answer that Woord cannot read")]
    public async Task Says_what_is_wrong(int status, string body, string message)
    {
        using var server = new FakeXaf(_ => new(status, body));
        Assert.Contains(message, await Fails(server));
    }

    [Fact]
    public async Task Does_not_wait_for_ever()
    {
        using var server = new FakeXaf(_ => new(200, Silent: true));
        using var impatient = new XafApi(server.Url, "Sam", Secret) { Patience = TimeSpan.FromSeconds(0.5) };
        Assert.Contains("takes too long", (await Assert.ThrowsAsync<XafException>(() => impatient.ReadAsync("Employee", ""))).Message);

        using var stop = new CancellationTokenSource(500);
        var source = new MergeSource { Kind = SourceKind.Xaf, Address = server.Url, UserName = "Sam", Password = Secret, Entity = "Employee" };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => source.LoadAsync(cancellation: stop.Token));

        server.Dispose();
        Assert.Contains("cannot be reached", (await Assert.ThrowsAsync<XafException>(() => source.LoadAsync())).Message);
        Assert.Contains("no secure connection", (await SecureTo(new FakeXaf(_ => Records("")))).Message);
    }

    static async Task<XafException> SecureTo(FakeXaf server)
    {
        using (server)
        {
            using var xaf = new XafApi(server.Url.Replace("http:", "https:"), "Sam", Secret);
            return await Assert.ThrowsAsync<XafException>(() => xaf.EntitiesAsync());
        }
    }

    // ---------------------------------------------------------------- columns and values

    [Fact]
    public async Task Records_can_differ_in_their_fields()
    {
        var table = await Table("""
            {"@odata.id":"x","ID":"a","Department":null,"Boss":null,"Tasks":[{"Subject":"x"},{"Subject":"y"}],"#Woord.Fire":{},"Tasks@odata.count":2},
            {"ID":"b","Extra":true,"Department":{"@odata.type":"#D","Title":"Sales","Office":null},"Tasks":[]},
            {"ID":"c","Department":{"Title":"HR","Office":{"City":"Delft"}},"Tasks":[{},{}],"Tasks@odata.nextLink":"Tasks?$skip=2","id":"small"}
            """);
        Assert.Equal(["ID", "Boss", "Tasks", "Extra", "Department Title", "Department Office City", "id2"], Columns(table));
        Assert.Equal([DBNull.Value, "Sales", "HR"], Column(table, "Department Title"));
        Assert.Equal([DBNull.Value, DBNull.Value, "Delft"], Column(table, "Department Office City"));
        Assert.Equal(["2", "0", "2+"], Column(table, "Tasks"));
        Assert.Equal([DBNull.Value, true, DBNull.Value], Column(table, "Extra"));
        Assert.Equal([DBNull.Value, DBNull.Value, "small"], Column(table, "id2"));
        Assert.Equal(["a", "b", "c"], Column(table, "ID"));
    }

    [Fact]
    public async Task Numbers_of_a_column_are_of_one_kind()
    {
        var table = await Table("""
            {"Whole":1,"Money":560,"Tiny":0,"Big":12345678901234567890,"Mixed":1,"Zero":0.00},
            {"Whole":null,"Money":112.50,"Tiny":1e-30,"Big":1,"Mixed":"one","Zero":0}
            """);
        Assert.Equal([1L, DBNull.Value], Column(table, "Whole"));
        Assert.Equal([560m, 112.50m], Column(table, "Money"));
        Assert.Equal([0d, 1e-30], Column(table, "Tiny"));
        Assert.Equal([12345678901234567890m, 1m], Column(table, "Big"));
        Assert.Equal(["1", "one"], Column(table, "Mixed"));
        Assert.Equal([0m, 0m], Column(table, "Zero"));
        Assert.Equal([2L], Column(await Table("""{"Tasks":[{},{}]}"""), "Tasks"));
        Assert.Equal([double.PositiveInfinity], Column(await Table("""{"N":1e309}"""), "N"));
    }

    [Fact]
    public async Task Dates_are_as_the_server_writes_them()
    {
        var table = await Table("""
            {"Due":"2026-12-31T00:00:00+01:00","Day":"2026-12-31","Zulu":"2026-07-01T23:30:00Z","At":"2026-12-28T07:37:56.0464771-05:00","Never":null,"Text":"2026-12-31","Code":"2026-13-01","Empty":""},
            {"Due":"0001-01-01T00:00:00Z","Day":null,"Zulu":"0001-01-01T00:00:00+01:00","At":"2026-12-28T07:37Z","Never":null,"Text":"soon","Code":"2026-01-01","Empty":""}
            """);
        Assert.Equal([new DateTime(2026, 12, 31), DBNull.Value], Column(table, "Due"));
        Assert.Equal([new DateTime(2026, 12, 31), DBNull.Value], Column(table, "Day"));
        Assert.Equal([new DateTime(2026, 7, 1, 23, 30, 0), DBNull.Value], Column(table, "Zulu"));
        Assert.Equal([new DateTime(2026, 12, 28, 7, 37, 56).AddTicks(464771), new DateTime(2026, 12, 28, 7, 37, 0)], Column(table, "At"));
        Assert.Equal([DBNull.Value, DBNull.Value], Column(table, "Never"));
        Assert.Equal(["2026-12-31", "soon"], Column(table, "Text"));
        Assert.Equal(["2026-13-01", "2026-01-01"], Column(table, "Code"));
        Assert.Equal(["", ""], Column(table, "Empty"));
        // Only a time: that is not empty.
        Assert.Equal([new DateTime(1, 1, 1, 8, 30, 0)], Column(await Table("""{"Start":"0001-01-01T08:30:00+01:00"}"""), "Start"));
    }

    // ---------------------------------------------------------------- the source and its window

    const string Service = """
        {"@odata.context":"x","value":[{"name":"Paycheck","kind":"EntitySet","url":"https://evil.example"},{"name":"Employee","kind":"EntitySet","url":"Employee"},{"name":"Me","kind":"Singleton","url":"Me"},{"name":"../x","kind":"EntitySet","url":"x"}]}
        """;

    [Fact]
    public void The_source_is_named_after_its_entity_and_is_no_database()
    {
        MergeSource source = new() { Kind = SourceKind.Xaf, Entity = "Employee" };
        Assert.Equal("Employee 2", source.Named(["Employee"]).Name);
        Assert.Equal("XAF application", (source with { Entity = "" }).Named([]).Name);
        Assert.Equal((false, false), (source.IsDatabase, source.IsFile));
        Assert.Equal([SourceKind.SqlServer, SourceKind.PostgreSql, SourceKind.Sqlite], MergeSource.Kinds.Select(k => k.Kind).Where(k => new MergeSource { Kind = k }.IsDatabase));
        foreach (var filled in new MergeSource[] { new() { Address = "x" }, new() { UserName = "x" }, new() { Password = "x" }, new() { Entity = "x" }, new() { Filter = "x" } }) Assert.False(filled.IsEmpty);
        Assert.True(new MergeSource { Kind = SourceKind.Xaf }.IsEmpty);
    }

    static IEnumerable<Control> All(Control control) => control.Controls.Cast<Control>().SelectMany(c => All(c).Prepend(c));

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
    public void The_window_signs_in_when_the_list_opens() => DocumentToolsTests.With("", async (_, _) =>
    {
        using var server = new FakeXaf(address => address == "/api/odata" ? new(200, Service) : address.Contains("Employee") ? Records("""{"Name":"Ann"},{"Name":"Bob"}""") : Records(""));
        MergeSource[] sources =
        [
            new() { Name = "Staff", Kind = SourceKind.Xaf, Address = server.Url, UserName = "Sam", Password = Secret + " ", Entity = "Employee", Filter = "Name ne null" },
            new() { Name = "Text", FilePath = @"C:\nowhere\a.csv" },
            new() { Name = "Open", Kind = SourceKind.Xaf, Address = "http://server.example", UserName = "John" },
            new() { Name = "Shop", Kind = SourceKind.Sqlite, ConnectionString = "x.db" }
        ];
        using var form = new DataSourceForm(sources, "Staff");
        form.Show();
        var list = All(form).OfType<ListBoxControl>().Single();
        var grid = All(form).OfType<DevExpress.XtraGrid.GridControl>().Single();
        var texts = All(form).OfType<TextEdit>().Where(e => e.GetType() == typeof(TextEdit)).ToList();
        var (name, address, user, password) = (texts[0], texts[1], texts[2], texts[3]);
        var (kind, entities) = (All(form).OfType<ComboBoxEdit>().First(), All(form).OfType<ComboBoxEdit>().Last());
        var note = All(form).OfType<LabelControl>().Single(l => l.Text.StartsWith("Without https"));
        SimpleButton Button(string text) => All(form).OfType<SimpleButton>().Single(b => b.Text == text);
        bool Says(string text) => All(form).OfType<LabelControl>().Any(l => l.Text.Contains(text));

        // Looking around changes nothing and signs in nowhere.
        foreach (var i in new[] { 1, 2, 3, 0, 2, 1, 0 })
        {
            list.SelectedIndex = i;
            Application.DoEvents();
            Assert.Equal(sources, form.Sources);
            Assert.Equal((i is 0 or 2, i == 2, i == 3, i == 1), (entities.Visible, note.Visible, Button("Connect").Visible, All(form).OfType<CheckEdit>().Single().Visible));
        }
        Assert.Empty(server.Requests);

        // A wrong password: no list, one login.
        entities.ShowPopup();
        Pump(() => list.Enabled && server.Requests.Count > 0);
        Assert.True(Says("does not accept this login"));
        Assert.Single(server.Requests);
        Assert.Empty(entities.Properties.Items);

        // The right one. Nothing can be changed in the meantime.
        password.Text = Secret;
        var opened = 0;
        entities.Popup += (_, _) => opened++;
        entities.ShowPopup();
        Assert.False(address.Enabled);
        Pump(() => opened > 0);
        Assert.Equal(["Employee", "Paycheck"], entities.Properties.Items.Cast<string>());
        entities.ClosePopup();
        Assert.Equal("Employee", form.Sources[0].Entity);
        Assert.Equal(3, server.Requests.Count);

        // A choice shows its records; another user has a list of his own.
        entities.SelectedItem = "Paycheck";
        Pump(() => list.Enabled && Says("0 records"));
        entities.SelectedItem = "Employee";
        Pump(() => list.Enabled && Says("2 records"));
        Assert.Equal(2, ((DataTable)grid.DataSource!).Rows.Count);
        Assert.Equal("/api/odata/Employee?$filter=Name ne null&$top=100", server.Addresses[^1]);
        user.Text = "John";
        Assert.Empty(entities.Properties.Items);
        Assert.Null(grid.DataSource); // those were of Sam
        Assert.Equal(("John", "Employee"), (form.Sources[0].UserName, form.Sources[0].Entity));
        user.Text = "Sam";

        // Add takes the login along, and nothing else.
        Button("Add").PerformClick();
        Assert.Equal(new MergeSource { Kind = SourceKind.Xaf, Address = server.Url, UserName = "Sam", Password = Secret }, form.Sources[^1]);
        Button("Remove").PerformClick();

        // The password does not stay behind in a source of another kind.
        list.SelectedIndex = 2;
        password.Text = "geheim";
        kind.SelectedIndex = 0;
        Assert.Equal(new MergeSource { Name = "Open" }, form.Sources[2]);

        list.SelectedIndex = 0;
        name.Text = "";
        Button("Use this data").PerformClick();
        Pump(() => form.Records != null);
        Assert.Equal(("Employee", 2, DialogResult.OK), (form.Source!.Name, form.Records!.Rows.Count, form.DialogResult));
        Assert.DoesNotContain("top", server.Addresses[^1]);
    });

    [Fact]
    public void The_window_can_close_while_it_signs_in() => DocumentToolsTests.With("", async (_, _) =>
    {
        using var nothing = new FakeXaf(_ => new(200, """{"value":[]}"""));
        using var silent = new FakeXaf(_ => Records("")) { Login = _ => new(200, Silent: true) };
        using var form = new DataSourceForm([new() { Kind = SourceKind.Xaf, Address = nothing.Url, UserName = "Sam", Password = Secret }], "");
        form.Show();
        var (list, entities) = (All(form).OfType<ListBoxControl>().Single(), All(form).OfType<ComboBoxEdit>().Last());
        entities.ShowPopup();
        Pump(() => list.Enabled && nothing.Requests.Count == 2);
        Assert.False(entities.IsPopupOpen);
        Assert.Contains(All(form).OfType<LabelControl>(), l => l.Text == "This application has no entities to read.");

        All(form).OfType<TextEdit>().Where(e => e.GetType() == typeof(TextEdit)).ElementAt(1).Text = silent.Url;
        entities.ShowPopup();
        Pump(() => silent.Requests.Count == 1);
        form.Close();
        for (var i = 0; i < 20; i++) { Application.DoEvents(); Thread.Sleep(10); }
        Assert.True(form.IsDisposed);
        Assert.Single(silent.Requests);
    });
}
