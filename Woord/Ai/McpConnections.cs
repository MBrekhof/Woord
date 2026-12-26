using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Woord.Ai;

/// <summary>An MCP server whose tools the chat may use. Remembered in the settings.</summary>
public sealed partial record McpServerSettings
{
    public string Name { get; init; } = "";
    /// <summary>A command as typed at a command prompt, or the http(s) address of a server that is already running.</summary>
    public string Target { get; init; } = "";
    /// <summary>Lines of NAME=value: environment variables for a command, headers for an address.</summary>
    public string Variables { get; init; } = "";
    public bool Enabled { get; init; } = true;

    /// <summary>Goes in front of the names of its tools, which may only have these characters.</summary>
    public string Prefix => Unsafe().Replace(Name.Trim(), "_");

    internal bool IsAddress => Target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || Target.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    public string? Problem()
    {
        if (Prefix.Trim('_').Length == 0) return "Fill in a name with letters or digits.";
        if (Target.Trim().Length == 0) return "Fill in the command or the address.";
        if (IsAddress && !Uri.TryCreate(Target, UriKind.Absolute, out _)) return "That address is not valid.";
        if (!IsAddress && Target.Count(c => c == '"') % 2 != 0) return "A quotation mark is missing in the command.";
        if (!IsAddress && Quoted().Replace(Target, "").AsSpan().ContainsAny("&|<>^")) return "Put the part of the command that has & | < > or ^ in it between quotation marks.";
        try { Pairs(); }
        catch (FormatException e) { return e.Message; }
        return null;
    }

    internal Dictionary<string, string> Pairs()
    {
        var pairs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in Variables.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var at = line.IndexOf('=');
            if (at < 1) throw new FormatException($"This line is not NAME=value: {line}");
            pairs[line[..at].Trim()] = line[(at + 1)..].Trim();
        }
        return pairs;
    }

    [GeneratedRegex(@"[^A-Za-z0-9_-]")] internal static partial Regex Unsafe();
    [GeneratedRegex("\"[^\"]*\"")] private static partial Regex Quoted();
}

public enum Approval { Deny, Once, Session }

/// <summary>What the user is asked before a tool of an MCP server runs. The arguments may hold text of the document.</summary>
public sealed record ToolCall(string Server, string Tool, string? Description, bool ReadOnly, string Arguments);

/// <summary>Keeps the MCP servers running while Woord is open and offers their tools to the chat.</summary>
public sealed class McpConnections(Func<IEnumerable<McpServerSettings>> servers, Func<ToolCall, CancellationToken, Task<Approval>> approve) : IAsyncDisposable
{
    const int MaxResult = 50000, MaxToolName = 64;
    static readonly JsonSerializerOptions Readable = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    readonly Dictionary<McpServerSettings, (McpConnection Connection, List<AITool> Tools)> connected = [];
    readonly List<McpConnection> open = []; // those that are still connecting too
    readonly Func<ToolCall, CancellationToken, Task<Approval>> approve = approve;
    readonly HashSet<McpServerSettings> failed = [];
    readonly HashSet<(McpServerSettings, string)> allowed = [];
    readonly SemaphoreSlim turn = new(1, 1); // after New chat, a second question can come while the first still connects
    readonly CancellationTokenSource closing = new();

    /// <summary>The tools of all servers that are switched on. A server that does not start is reported once and skipped.</summary>
    public async Task<List<AITool>> ToolsAsync(Action<string, bool> report, CancellationToken cancellation)
    {
        ObjectDisposedException.ThrowIf(closing.IsCancellationRequested, this);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellation, closing.Token);
        await turn.WaitAsync(either.Token);
        try
        {
            var wanted = servers().Where(s => s.Enabled).ToList();
            // Changed settings make another key, so an edited server is stopped here and started again below.
            foreach (var (server, (connection, _)) in connected.Where(c => !wanted.Contains(c.Key) || c.Value.Connection.Broken).ToList())
            {
                connected.Remove(server);
                await CloseAsync(connection);
            }
            foreach (var server in wanted.Where(s => !connected.ContainsKey(s) && !failed.Contains(s)))
            {
                report($"connecting to {server.Name}", false);
                try { connected[server] = await ConnectAsync(server, either.Token); }
                catch (Exception e) when (!either.IsCancellationRequested)
                {
                    failed.Add(server);
                    report($"{server.Name} is not available: {e.Message}", true);
                }
            }
            return [.. wanted.Where(connected.ContainsKey).SelectMany(s => connected[s].Tools)];
        }
        finally { turn.Release(); }
    }

    /// <summary>Gives servers that did not start another chance.</summary>
    public void Retry() => failed.Clear();

    async Task<(McpConnection, List<AITool>)> ConnectAsync(McpServerSettings server, CancellationToken cancellation)
    {
        var connection = Open(server);
        try
        {
            var names = new HashSet<string>();
            var tools = new List<AITool>();
            foreach (var tool in await connection.ToolsAsync(cancellation))
            {
                var name = $"{server.Prefix}__{McpServerSettings.Unsafe().Replace(tool.Name, "_")}";
                if (name.Length > MaxToolName) name = name[..MaxToolName];
                for (var n = 2; !names.Add(name); n++) name = $"{name[..Math.Min(name.Length, MaxToolName - 3)]}_{n}";
                tools.Add(new Asking(this, server, connection, tool, tool.WithName(name)));
            }
            return (connection, tools);
        }
        catch
        {
            await CloseAsync(connection);
            throw;
        }
    }

    McpConnection Open(McpServerSettings server)
    {
        lock (open)
        {
            ObjectDisposedException.ThrowIf(closing.IsCancellationRequested, this); // nobody would stop it any more
            var connection = new McpConnection(server);
            open.Add(connection);
            return connection;
        }
    }

    async Task CloseAsync(McpConnection connection)
    {
        await connection.DisposeAsync();
        lock (open) open.Remove(connection);
    }

    /// <summary>The names of the tools, to try out settings that have not been saved yet.</summary>
    public async Task<List<string>> TryAsync(McpServerSettings server, CancellationToken cancellation)
    {
        var connection = Open(server);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellation, closing.Token);
        try { return [.. (await connection.ToolsAsync(either.Token)).Select(t => t.Name)]; }
        finally { await CloseAsync(connection); }
    }

    static string Text(CallToolResult result)
    {
        var parts = result.Content.Select(c => c switch
        {
            TextContentBlock text => text.Text,
            EmbeddedResourceBlock { Resource: TextResourceContents resource } => resource.Text,
            ResourceLinkBlock link => link.Uri,
            _ => $"[{c.Type}, not shown]"
        });
        var text = string.Join("\n", parts);
        if (text.Length == 0 && result.StructuredContent is { } structured) text = structured.ToString();
        if (text.Length > MaxResult) text = text[..MaxResult] + $"\n(Cut off: the result has {text.Length} characters.)";
        return result.IsError == true ? "Error: " + text : text;
    }

    public async ValueTask DisposeAsync()
    {
        closing.Cancel();
        List<McpConnection> all;
        lock (open) all = [.. open];
        await Task.WhenAll(all.Select(CloseAsync));
    }

    /// <summary>Asks the user first. The model decides on a call after reading documents, so on somebody else's text.</summary>
    sealed class Asking(McpConnections owner, McpServerSettings server, McpConnection connection, McpClientTool tool, AIFunction renamed) : DelegatingAIFunction(renamed)
    {
        protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
        {
            // The hint comes from the server itself, so it only decides whether "for this session" is offered.
            var readOnly = tool.ProtocolTool.Annotations?.ReadOnlyHint == true;
            if (!readOnly || !owner.allowed.Contains((server, tool.Name))) // after a restart the same name can be another tool
            {
                var call = new ToolCall(server.Name, tool.Name, tool.Description, readOnly, JsonSerializer.Serialize(arguments.ToDictionary(), Readable));
                switch (await owner.approve(call, cancellationToken))
                {
                    case Approval.Deny: return "The user did not allow this call. Do not try it again unless the user asks.";
                    case Approval.Session when readOnly: owner.allowed.Add((server, tool.Name)); break;
                }
            }
            try { return Text(await tool.CallAsync(arguments.ToDictionary(), cancellationToken: cancellationToken)); }
            catch (Exception e) when (e is HttpRequestException or IOException)
            {
                connection.Broken = true; // a web server that was restarted no longer knows us; the next question connects again
                throw;
            }
        }
    }
}

/// <summary>
/// One server, and its process when Woord started it. The SDK can start processes too, but it takes a command apart and puts
/// it together again differently, looks for the program in the current folder first (where a downloaded document may have
/// company), and gives up on a stubborn one no sooner than Woord itself does.
/// </summary>
sealed class McpConnection(McpServerSettings server) : IAsyncDisposable
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);

    readonly Queue<string> errors = [];
    McpClient? client;
    Process? process;
    Task? stopping;

    public bool Broken { get => field || client is { Completion.IsCompleted: true }; set; }

    public async Task<IList<McpClientTool>> ToolsAsync(CancellationToken cancellation)
    {
        try
        {
            cancellation.ThrowIfCancellationRequested();
            var created = await McpClient.CreateAsync(server.IsAddress
                ? new HttpClientTransport(new() { Endpoint = new Uri(server.Target), Name = server.Name, AdditionalHeaders = server.Pairs() })
                : Start(), new() { ClientInfo = new() { Name = "Woord", Version = "1.0" } }, cancellationToken: cancellation);
            bool late;
            lock (errors) (client, late) = (created, stopping != null);
            if (late) await created.DisposeAsync(); // StopAsync may have been there already
            cancellation.ThrowIfCancellationRequested();
            return await created.ListToolsAsync(cancellationToken: cancellation);
        }
        catch (Exception) when (cancellation.IsCancellationRequested) { throw new OperationCanceledException(cancellation); } // whatever else broke because of it
        catch (Exception e) when (process != null)
        {
            // What the program said on its way out tells more than that the connection was lost.
            process.WaitForExit(200);
            lock (errors) throw errors.Count == 0 ? e : new IOException(string.Join(" ", errors), e);
        }
    }

    StreamClientTransport Start()
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/d /s /c \"{server.Target}\"")
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
            WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        };
        // Not everything Woord itself was started with: that could include keys the server has no business with.
        start.Environment.Clear();
        foreach (var (name, value) in StdioClientTransportOptions.GetDefaultEnvironmentVariables()) start.Environment[name] = value;
        foreach (var (name, value) in server.Pairs()) start.Environment[name] = value;
        lock (errors) // stopping waits until all of this is done
        {
            ObjectDisposedException.ThrowIf(stopping != null, this);
            process = Process.Start(start)!;
            process.ErrorDataReceived += (_, e) =>
            {
                if (string.IsNullOrWhiteSpace(e.Data)) return;
                lock (errors)
                {
                    errors.Enqueue(e.Data.Trim());
                    if (errors.Count > 5) errors.Dequeue();
                }
            };
            process.BeginErrorReadLine();
            return new StreamClientTransport(process.StandardInput.BaseStream, process.StandardOutput.BaseStream);
        }
    }

    public ValueTask DisposeAsync()
    {
        lock (errors) return new(stopping ??= StopAsync());
    }

    /// <summary>The process goes first: the client could be waiting for it.</summary>
    async Task StopAsync()
    {
        if (process != null)
        {
            try { process.StandardInput.BaseStream.Close(); } // the sign to stop
            catch (IOException) { }
            using var patience = new CancellationTokenSource(Patience);
            try { await process.WaitForExitAsync(patience.Token).ConfigureAwait(false); }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (Exception e) when (e is InvalidOperationException or Win32Exception or AggregateException) { } // gone after all
            }
        }
        try { if (client != null) await client.DisposeAsync().ConfigureAwait(false); }
        catch (Exception) { } // saying goodbye to a server that is gone already
        process?.Dispose();
    }
}
