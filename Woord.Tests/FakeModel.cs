using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Woord.Tests;

/// <summary>A language model on this computer that speaks the OpenAI protocol and answers with what the test prepared.</summary>
public sealed class FakeModel : IDisposable
{
    /// <summary>One answer: text, a call of a tool, or a body as it is.</summary>
    public sealed record Reply(string Text = "", string Tool = "", object? Arguments = null, int Status = 200, int DelayPerWord = 0, bool BreaksOff = false, string? Raw = null);

    readonly HttpListener listener = new();
    readonly Func<JsonNode, Reply> answer;

    public string Url { get; }
    public List<(string Path, string Authorization, JsonNode? Body)> Requests { get; } = [];

    public FakeModel(Func<JsonNode, Reply> answer, int port = 0)
    {
        this.answer = answer;
        if (port == 0)
        {
            using var free = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            free.Start();
            port = ((IPEndPoint)free.LocalEndpoint).Port;
        }
        Url = $"http://127.0.0.1:{port}/v1";
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        _ = Serve();
    }

    /// <summary>Gives the prepared answers one after the other.</summary>
    public FakeModel(params Reply[] replies) : this(Queue(replies)) { }

    static Func<JsonNode, Reply> Queue(Reply[] replies)
    {
        var next = 0;
        return _ => replies[next++];
    }

    async Task Serve()
    {
        while (listener.IsListening)
        {
            HttpListenerContext context;
            try { context = await listener.GetContextAsync(); }
            catch (Exception) { return; }
            _ = Task.Run(async () => { try { await Handle(context); } catch (Exception) { /* the client hung up */ } });
        }
    }

    async Task Handle(HttpListenerContext context)
    {
        var text = await new StreamReader(context.Request.InputStream).ReadToEndAsync();
        var body = text.Length == 0 ? null : JsonNode.Parse(text);
        lock (Requests) Requests.Add((context.Request.Url!.AbsolutePath, context.Request.Headers["Authorization"] ?? context.Request.QueryString["key"] ?? "", body));
        var response = context.Response;
        response.ContentType = "application/json";
        using var output = new StreamWriter(response.OutputStream, new UTF8Encoding(false)) { AutoFlush = true };
        if (body == null)
        {
            await output.WriteAsync("""{"object":"list","data":[{"id":"small-model","object":"model"},{"id":"big-model","object":"model"}]}""");
            return;
        }

        var reply = answer(body);
        response.StatusCode = reply.Status;
        if (reply.Raw != null)
        {
            if (reply.DelayPerWord > 0) await Task.Delay(reply.DelayPerWord);
            await output.WriteAsync(reply.Raw);
            return;
        }
        if (reply.Status != 200)
        {
            await output.WriteAsync(JsonSerializer.Serialize(new { error = new { message = reply.Text } }));
            return;
        }
        object? calls = reply.Tool == "" ? null : new[]
        {
            new { index = 0, id = "call_" + Guid.NewGuid().ToString("n"), type = "function", function = new { name = reply.Tool, arguments = JsonSerializer.Serialize(reply.Arguments ?? new { }) } }
        };
        var finish = calls == null ? "stop" : "tool_calls";
        if (body["stream"]?.GetValue<bool>() != true)
        {
            var message = new Dictionary<string, object?> { ["role"] = "assistant", ["content"] = calls == null ? reply.Text : null };
            if (calls != null) message["tool_calls"] = calls;
            await output.WriteAsync(JsonSerializer.Serialize(new { id = "c", @object = "chat.completion", created = 1, model = "x", choices = new[] { new { index = 0, message, finish_reason = finish } } }));
            return;
        }
        response.ContentType = "text/event-stream";
        response.SendChunked = true;
        Task Send(object delta, string? finishReason = null) =>
            output.WriteAsync($"data: {JsonSerializer.Serialize(new { id = "c", @object = "chat.completion.chunk", created = 1, model = "x", choices = new[] { new { index = 0, delta, finish_reason = finishReason } } })}\n\n");
        if (calls != null) await Send(new { role = "assistant", tool_calls = calls });
        else
            foreach (var word in reply.Text.Split(' ').Select((w, i) => i == 0 ? w : " " + w))
            {
                await Send(new { role = "assistant", content = word });
                if (reply.DelayPerWord > 0) await Task.Delay(reply.DelayPerWord);
            }
        if (reply.BreaksOff)
        {
            await output.WriteAsync("data: {\"error\":{\"message\":\"overloaded\"}}\n\n");
            return;
        }
        await Send(new { }, finish);
        await output.WriteAsync("data: [DONE]\n\n");
    }

    public void Dispose() => listener.Close();
}
