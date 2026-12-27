using System.Collections.Concurrent;
using System.ComponentModel;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LlmTornado.Code;
using Microsoft.Extensions.AI;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Woord.Ai;

namespace Woord.Tests;

/// <summary>This test program is also the MCP server that the tests start: Woord.Tests.exe --mcp</summary>
static class Program
{
    static async Task Main(string[] args)
    {
        if (args is ["--hold-copy", var settings]) // MacroFolderTests kills it
        {
            AppSettings.DefaultPath = settings;
            using var copy = RecoveryCopy.Create([.. Enumerable.Repeat((byte)7, 100000)], "Killed", ".docx");
            Console.WriteLine("held");
            Thread.Sleep(60000);
            return;
        }
        if (args is ["--resave", var from, var to]) // ChartTests: what Woord's own window makes of a file
        {
            var window = new Thread(() =>
            {
                using var form = new Form1();
                var editor = form.Controls.OfType<DevExpress.XtraRichEdit.RichEditControl>().Single();
                editor.LoadDocument(from);
                editor.SaveDocument(to, DevExpress.XtraRichEdit.DocumentFormat.OpenXml);
            });
            window.SetApartmentState(ApartmentState.STA);
            window.Start();
            window.Join();
            return;
        }
        if (args is ["--save", var folder])
        {
            var window = new Thread(() => SafeFileTests.SaveInWindow(folder));
            window.SetApartmentState(ApartmentState.STA);
            window.Start();
            window.Join();
            return;
        }
        if (args is ["--autosave", var kind, var place])
        {
            var window = new Thread(() => AutosaveTests.InWindow(kind, place));
            window.SetApartmentState(ApartmentState.STA);
            window.Start();
            window.Join();
            return;
        }
        if (args is not ["--mcp", ..]) return; // the test runner does not come this way
        static McpServerTool Tool(Delegate method, string name, bool readOnly = false) => McpServerTool.Create(method, new() { Name = name, ReadOnly = readOnly, Description = "About " + name });
        if (args.Contains("refuse"))
        {
            Console.Error.WriteLine("No token given.");
            return;
        }
        if (args.Contains("stubborn")) new Thread(() => Thread.Sleep(60000)).Start(); // stays when it is asked to stop
        await using var server = McpServer.Create(new StdioServerTransport("test"), new McpServerOptions
        {
            ServerInfo = new() { Name = "test", Version = "1" },
            ToolCollection =
            [
                Tool(([Description("Whom to look up")] string person) => $"{person} lives in Utrecht", "look.up", readOnly: true),
                Tool((string text) => "sent " + text, "send"),
                Tool(() => string.Join(" ", args[1..]) + "|" + Environment.GetEnvironmentVariable("TOKEN") + "|" + Environment.GetEnvironmentVariable("WOORD_TEST_SECRET"), "start"),
                Tool(() => new string('x', 60000), "long"),
                Tool(() => Environment.CurrentDirectory, "folder"),
                Tool(() => { Thread.Sleep(60000); }, "slow"),
                Tool(() => Environment.ProcessId, "id"),
                Tool(() => { Environment.Exit(3); }, "crash"),
                Tool(string () => throw new InvalidOperationException("no"), "fail")
            ]
        });
        await server.RunAsync();
    }
}

public sealed class McpTests : IAsyncDisposable
{
    static readonly string Exe = Path.Combine(AppContext.BaseDirectory, "Woord.Tests.exe");

    readonly List<McpServerSettings> servers = [new() { Name = "my server", Target = $"\"{Exe}\" --mcp \"two words\" three", Variables = "TOKEN=abc=1\n" }];
    readonly List<ToolCall> asked = [];
    readonly List<string> reports = [];
    readonly McpConnections connections;
    Approval answer = Approval.Once;

    public McpTests() => connections = new(() => servers, (call, _) => { asked.Add(call); return Task.FromResult(answer); });

    public ValueTask DisposeAsync() => connections.DisposeAsync();

    Task<List<AITool>> Tools() => connections.ToolsAsync((text, _) => reports.Add(text), default);

    async Task<string> Call(string name, params (string, object?)[] arguments) =>
        $"{await (await Tools()).Cast<AIFunction>().Single(t => t.Name == name).InvokeAsync(new AIFunctionArguments(arguments.ToDictionary(a => a.Item1, a => a.Item2)))}";

    [Fact]
    public async Task Starts_a_server_once_and_passes_only_its_own_variables()
    {
        Environment.SetEnvironmentVariable("WOORD_TEST_SECRET", "secret");
        Assert.Equal("two words three|abc=1|", await Call("my_server__start"));
        Assert.Superset(new HashSet<string> { "my_server__crash", "my_server__look_up" }, (await Tools()).Select(t => t.Name).ToHashSet());
        Assert.Equal(["connecting to my server"], reports);
    }

    [Fact]
    public async Task Asks_before_every_call_and_shows_what_is_sent()
    {
        Assert.Equal("sent <b>é \"x\"</b>", await Call("my_server__send", ("text", "<b>é \"x\"</b>")));
        var call = Assert.Single(asked);
        Assert.Equal(("my server", "send", "About send", false), (call.Server, call.Tool, call.Description, call.ReadOnly));
        Assert.Contains("\"text\": \"<b>é \\\"x\\\"</b>\"", call.Arguments);

        answer = Approval.Session; // not offered for a tool that changes things, so it counts once
        await Call("my_server__send", ("text", "y"));
        answer = Approval.Deny;
        Assert.StartsWith("The user did not allow this call.", await Call("my_server__send", ("text", "z")));
        Assert.Equal(3, asked.Count);
    }

    [Fact]
    public async Task Approval_for_the_session_is_for_that_tool_only()
    {
        answer = Approval.Session;
        Assert.Equal("Anna lives in Utrecht", await Call("my_server__look_up", ("person", "Anna")));
        answer = Approval.Deny;
        Assert.Equal("Bob lives in Utrecht", await Call("my_server__look_up", ("person", "Bob")));
        Assert.StartsWith("The user did not allow", await Call("my_server__start"));
    }

    [Fact]
    public async Task Long_and_failing_results()
    {
        Assert.EndsWith("(Cut off: the result has 60000 characters.)", await Call("my_server__long"));
        Assert.StartsWith("Error: ", await Call("my_server__fail"));
    }

    [Fact]
    public async Task A_crashed_server_is_started_again()
    {
        await Assert.ThrowsAnyAsync<Exception>(() => Call("my_server__crash"));
        Assert.Equal("sent again", await Call("my_server__send", ("text", "again")));
        Assert.Equal(2, reports.Count);
    }

    [Fact]
    public async Task A_missing_server_is_reported_once_and_the_others_work()
    {
        servers.Insert(0, new() { Name = "gone", Target = @"C:\does\not\exist.exe" });
        servers.Insert(1, new() { Name = "refuses", Target = $"\"{Exe}\" --mcp refuse" });
        servers.Add(new() { Name = "off", Target = "never started", Enabled = false });
        Assert.Equal("sent x", await Call("my_server__send", ("text", "x")));
        await Tools();
        Assert.Single(reports, r => r.StartsWith("gone is not available: "));
        Assert.Contains("refuses is not available: No token given.", reports);
        connections.Retry();
        await Tools();
        Assert.Equal(2, reports.Count(r => r.StartsWith("gone is not available: ")));

        servers.Clear();
        Assert.Empty(await Tools());
    }

    [Theory]
    [InlineData("\"C:\\My Docs\" a&b", null)]
    [InlineData("\"C:\\My Docs\" \"https://x/?a=1&b=2\"", "C:\\My Docs https://x/?a=1&b=2")]
    [InlineData("{\\\"a\\\":1}", "{\"a\":1}")]
    public async Task A_command_works_as_at_the_prompt(string arguments, string? received)
    {
        var folder = Directory.CreateTempSubdirectory("woord test ").FullName;
        try
        {
            // Both a program with a space in its path and a .cmd file, which is what npx is.
            foreach (var file in new[] { "a b.cmd", "npx.cmd" }) File.WriteAllText(Path.Combine(folder, file), $"@\"{Exe}\" %*\r\n");
            servers[0] = servers[0] with { Target = $"\"{folder}\\a b.cmd\" --mcp {arguments}", Variables = "" };
            if (received == null) Assert.StartsWith("Put the part", servers[0].Problem());
            else Assert.Equal(received + "||", await Call("my_server__start"));
        }
        finally
        {
            await connections.DisposeAsync();
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public async Task Does_not_look_for_the_program_beside_a_document()
    {
        Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), await Call("my_server__folder"));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("stubborn", false)]
    [InlineData("stubborn", true)]
    public async Task Leaves_no_process_behind(string kind, bool busy)
    {
        servers[0] = servers[0] with { Target = $"\"{Exe}\" --mcp {kind}" };
        var process = System.Diagnostics.Process.GetProcessById(int.Parse(await Call("my_server__id")));
        var call = busy ? Call("my_server__slow") : Task.FromResult("");
        if (busy) await Task.Delay(500);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        await connections.DisposeAsync();
        Assert.True(process.WaitForExit(1000));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(4), $"{watch.Elapsed}");
        if (busy) await Assert.ThrowsAnyAsync<Exception>(() => call);
    }

    [Fact]
    public async Task Closing_while_connecting_leaves_no_process_behind()
    {
        var mark = Guid.NewGuid().ToString("n");
        var file = Path.Combine(Path.GetTempPath(), mark);
        // Never answers, so that connecting goes on. The mark goes when the program is stopped.
        servers[0] = servers[0] with { Target = $"powershell -NoProfile -Command \"$PID | Set-Content '{file}'; Start-Sleep 60\"" };
        var tools = Tools();
        while (!File.Exists(file) || new FileInfo(file).Length == 0) await Task.Delay(100);
        await Task.Delay(200);
        var process = System.Diagnostics.Process.GetProcessById(int.Parse(File.ReadAllText(file)));
        await connections.DisposeAsync();
        Assert.True(process.WaitForExit(1000));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tools);
        File.Delete(file);
    }

    [Fact]
    public async Task Closing_while_connecting_starts_no_other_server()
    {
        servers.Insert(0, new() { Name = "silent", Target = "powershell -NoProfile -Command \"Start-Sleep 60\"" });
        var tools = Tools();
        await Task.Delay(1000);
        await connections.DisposeAsync();
        await Record.ExceptionAsync(() => tools);
        Assert.Equal(["connecting to silent"], reports.Where(r => r.StartsWith("connecting")));
        await Assert.ThrowsAsync<ObjectDisposedException>(Tools);
    }

    [Theory]
    [InlineData("powershell -NoProfile -Command \"Start-Sleep 60\"")]
    [InlineData("http://127.0.0.1:{0}/")]
    public async Task Closing_during_a_test_of_a_server_ends_it(string target)
    {
        using var silent = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0); // takes the call and never answers
        silent.Start();
        var trying = connections.TryAsync(new() { Name = "silent", Target = string.Format(target, ((IPEndPoint)silent.LocalEndpoint).Port) }, default);
        await Task.Delay(500);
        await connections.DisposeAsync();
        Assert.Same(trying, await Task.WhenAny(trying, Task.Delay(3000)));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => trying);
    }

    [Fact]
    public async Task Closing_at_any_moment_leaves_nothing_behind()
    {
        for (var delay = 0; delay < 160; delay += 20)
        {
            var mark = Guid.NewGuid().ToString("n");
            var own = new McpConnections(() => [servers[0] with { Target = $"\"{Exe}\" --mcp {mark}" }], (_, _) => Task.FromResult(Approval.Once));
            var tools = own.ToolsAsync((_, _) => { }, default);
            await Task.Delay(delay);
            await own.DisposeAsync();
            if (await Record.ExceptionAsync(() => tools) is { } e) Assert.IsAssignableFrom<OperationCanceledException>(e);
        }
    }

    [Fact]
    public async Task Two_questions_at_once_start_a_server_once()
    {
        var both = await Task.WhenAll(Tools(), Tools());
        var ids = new List<string>();
        foreach (var tools in both) ids.Add($"{await tools.Cast<AIFunction>().Single(t => t.Name == "my_server__id").InvokeAsync(new())}");
        Assert.Equal(ids[0], ids[1]);
        Assert.Single(reports);
    }

    [Fact]
    public async Task Approval_for_the_session_ends_when_the_tool_is_no_longer_read_only()
    {
        using var web = new WebServer { ReadOnly = true };
        servers[0] = new() { Name = "web", Target = web.Url };
        answer = Approval.Session;
        await Call("web__ask");
        await Call("web__ask");
        Assert.Single(asked);
        web.ReadOnly = false;
        web.Restart();
        await Assert.ThrowsAnyAsync<Exception>(() => Call("web__ask"));
        await Call("web__ask");
        Assert.Equal(2, asked.Count);
    }

    [Fact]
    public async Task A_web_server_gets_the_headers_and_may_be_restarted()
    {
        using var web = new WebServer();
        servers[0] = new() { Name = "web", Target = web.Url, Variables = "Authorization=Bearer abc=" };
        Assert.Equal("answer 1", await Call("web__ask"));
        Assert.All(web.Authorization, a => Assert.Equal("Bearer abc=", a));
        web.Restart();
        await Assert.ThrowsAnyAsync<Exception>(() => Call("web__ask")); // it does not know us any more
        Assert.Equal("answer 2", await Call("web__ask"));
    }

    /// <summary>As much of an MCP server on the web as the test needs.</summary>
    sealed class WebServer : IDisposable
    {
        readonly HttpListener listener = new();
        int session = 1;
        public bool ReadOnly { get; set; }
        public string Url { get; }
        public ConcurrentBag<string?> Authorization { get; } = [];

        public WebServer()
        {
            using var free = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            free.Start();
            Url = $"http://127.0.0.1:{((IPEndPoint)free.LocalEndpoint).Port}/";
            free.Stop();
            listener.Prefixes.Add(Url);
            listener.Start();
            _ = Serve();
        }

        public void Restart() => session++;
        public void Dispose() => listener.Close();

        async Task Serve()
        {
            while (true)
            {
                HttpListenerContext context;
                try { context = await listener.GetContextAsync(); }
                catch (Exception) { return; }
                try { await Answer(context.Request, context.Response); }
                catch (Exception) { } // the client hung up
                finally { context.Response.Close(); }
            }
        }

        async Task Answer(HttpListenerRequest request, HttpListenerResponse response)
        {
            Authorization.Add(request.Headers["Authorization"]);
            if (request.HttpMethod != "POST") { response.StatusCode = 405; return; }
            var message = (await JsonNode.ParseAsync(request.InputStream))!;
            var method = (string?)message["method"];
            if (method is "tools/list" or "tools/call" && request.Headers["Mcp-Session-Id"] != $"s{session}") { response.StatusCode = 400; return; }
            if (message["id"] == null) { response.StatusCode = 202; return; }
            object? result = method switch
            {
                "initialize" => new { protocolVersion = "2025-06-18", capabilities = new { tools = new { } }, serverInfo = new { name = "web", version = "1" } },
                "tools/list" => new { tools = new[] { new { name = "ask", inputSchema = new { type = "object" }, annotations = new { readOnlyHint = ReadOnly } } } },
                "tools/call" => new { content = new[] { new { type = "text", text = $"answer {session}" } } },
                _ => null
            };
            if (method == "initialize") response.Headers["Mcp-Session-Id"] = $"s{session}";
            response.ContentType = "application/json";
            var answer = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = message["id"]!.DeepClone() };
            if (result != null) answer["result"] = JsonSerializer.SerializeToNode(result);
            else answer["error"] = new JsonObject { ["code"] = -32601, ["message"] = "Method not found" };
            await response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(answer.ToJsonString()));
        }
    }

    [Fact]
    public void Shows_what_cannot_be_seen()
    {
        Assert.Equal("{\n  \"a\": \"caf\u00e9 \ud83d\ude00 \\u200B\\u202Edoc\\u00A0x\\uDB40\\uDD01\"\n}", ApprovalForm.Unmasked("{\n  \"a\": \"caf\u00e9 \ud83d\ude00 \u200b\u202edoc\u00a0x\udb40\udd01\"\n}"));
    }

    [Fact]
    public async Task The_model_gets_and_uses_the_tools()
    {
        using var model = new FakeModel(new FakeModel.Reply(Tool: "my_server__look_up", Arguments: new { person = "Anna" }), new FakeModel.Reply("In Utrecht."));
        var profile = new AiProfile { Provider = LLmProviders.Custom, BaseUrl = model.Url, Model = "m" };
        using var client = new ChatClientBuilder(new AiClient(() => profile)).UseFunctionInvocation().Build();
        Assert.Equal("In Utrecht.", (await client.GetResponseAsync("Where does Anna live?", new() { Tools = await Tools() })).Text);
        Assert.Contains("Anna lives in Utrecht", model.Requests[1].Body!["messages"]!.AsArray().Last()!.ToJsonString());
        Assert.Contains("Whom to look up", model.Requests[0].Body!["tools"]!.ToJsonString());
    }

    [Theory]
    [InlineData("", "x", "", "Fill in a name")]
    [InlineData("a", " ", "", "Fill in the command")]
    [InlineData("a", "http://", "", "That address")]
    [InlineData("a", "\"", "", "A quotation mark")]
    [InlineData("a", "npx x https://x/?a=1&b=2", "", "Put the part")]
    [InlineData("a", "x", "TOKEN", "This line is not NAME=value: TOKEN")]
    [InlineData("a", "https://example.com/mcp", "Authorization=Bearer x=", null)]
    public void Says_what_is_wrong_with_the_settings(string name, string target, string variables, string? expected)
    {
        var problem = new McpServerSettings { Name = name, Target = target, Variables = variables }.Problem();
        if (expected == null) Assert.Null(problem); else Assert.StartsWith(expected, problem);
    }
}
