using System.ComponentModel;
using LlmTornado.Code;
using Microsoft.Extensions.AI;
using Woord.Ai;

namespace Woord.Tests;

public class AiClientTests
{
    static AiProfile Profile(FakeModel model) => new() { Provider = LLmProviders.Custom, BaseUrl = model.Url, Model = "some-model", ApiKey = "key-123" };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Sends_what_every_provider_accepts_and_runs_tools(bool streaming)
    {
        using var model = new FakeModel(new FakeModel.Reply(Tool: "add_one", Arguments: new { number = 41 }), new FakeModel.Reply("It is 42."));
        [Description("Adds one")] int AddOne([Description("The number")] int number) => number + 1;
        using var client = new ChatClientBuilder(new AiClient(() => Profile(model))).UseFunctionInvocation().Build();
        // The way DevExpress asks: system messages on both sides, and a temperature.
        List<ChatMessage> messages = [new(ChatRole.System, "First rule"), new(ChatRole.User, "How much?"), new(ChatRole.System, "Last rule")];
        var options = new ChatOptions { Temperature = 1, Tools = [AIFunctionFactory.Create(AddOne, "add_one")], Instructions = "Be brief" };

        var text = streaming ? string.Concat(await client.GetStreamingResponseAsync(messages, options).Select(u => u.Text).ToListAsync()) : (await client.GetResponseAsync(messages, options)).Text;

        Assert.Equal("It is 42.", text);
        Assert.Equal(2, model.Requests.Count);
        foreach (var (path, authorization, body) in model.Requests)
        {
            Assert.Equal("/v1/chat/completions", path);
            Assert.Equal("Bearer key-123", authorization);
            Assert.Equal("some-model", (string?)body!["model"]);
            Assert.Null(body["temperature"]);
            Assert.DoesNotContain("Resolved", body.ToJsonString());
            Assert.Equal("add_one", (string?)body["tools"]![0]!["function"]!["name"]);
            var system = Assert.Single(body["messages"]!.AsArray(), m => (string?)m!["role"] == "system");
            Assert.Same(body["messages"]![0], system);
            Assert.Contains("Be brief\\n\\nFirst rule\\n\\nLast rule", system!.ToJsonString());
        }
        Assert.Contains("42", model.Requests[1].Body!["messages"]!.AsArray().Last()!.ToJsonString());
        Assert.Equal(1, options.Temperature); // the caller's own options stay as they were
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("/v1", "/v1")]
    [InlineData("/v1/", "/v1")]
    [InlineData("/openai/v1", "/openai/v1")]
    public async Task Uses_the_address_as_typed(string typed, string path)
    {
        using var model = new FakeModel(new FakeModel.Reply("ok"));
        var profile = Profile(model);
        profile.BaseUrl = model.Url[..^3] + typed;
        await new AiClient(() => profile).GetResponseAsync("hi");
        Assert.Equal((path == "" ? "/v1" : path) + "/chat/completions", model.Requests[0].Path);
    }

    [Fact]
    public async Task Lists_the_models()
    {
        using var model = new FakeModel();
        Assert.Equal(["big-model", "small-model"], await Profile(model).ModelsAsync(default));
        Assert.Equal("/v1/models", model.Requests[0].Path);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Tells_what_the_provider_said(bool streaming)
    {
        using var model = new FakeModel(_ => new("The model some-model does not exist", Status: 404));
        var client = new AiClient(() => Profile(model));
        var error = await Assert.ThrowsAnyAsync<Exception>(async () => { if (streaming) await client.GetStreamingResponseAsync("hi").ToListAsync(); else await client.GetResponseAsync("hi"); });
        Assert.Equal("The model some-model does not exist", error.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Never_shows_the_key(bool streaming)
    {
        using var model = new FakeModel(_ => new(Status: 502, Raw: "<html>Bad gateway</html>"));
        var client = new AiClient(() => Profile(model));
        var error = await Assert.ThrowsAnyAsync<Exception>(async () => { if (streaming) await client.GetStreamingResponseAsync("hi").ToListAsync(); else await client.GetResponseAsync("hi"); });
        Assert.Contains("Bad gateway", error.Message);
        Assert.DoesNotContain("key-123", error.ToString());
    }

    [Fact]
    public void Keeps_what_was_said_and_blanks_out_the_key()
    {
        const string request = ". Request: {\"Authorization\":[\"Bearer abcdefgh1\"],\"message\":\"no\"}. ";
        static string Said(string message) => AiClient.Readable(new Exception(message, new Exception("abcdefgh1")), "abcdefgh1").ToString().Split(": ", 2)[1];
        Assert.Equal("Invalid model", Said("Content: 400 Bad Request: {\"error\":{\"message\":\"Invalid model\"}}" + request));
        Assert.Equal("Content: Bad Request: {nothing}", Said("Content: Bad Request: {nothing}" + request));
        Assert.Equal("No access with ***", Said("No access with abcdefgh1"));
        Assert.Equal("The provider refused the request without saying why.", Said(request));
    }

    [Fact]
    public async Task Stops_when_asked()
    {
        using var model = new FakeModel(_ => new(string.Join(' ', Enumerable.Repeat("word", 1000)), DelayPerWord: 20));
        using var stop = new CancellationTokenSource();
        var words = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in new AiClient(() => Profile(model)).GetStreamingResponseAsync("hi", cancellationToken: stop.Token))
                if (++words == 3) stop.Cancel();
        });
        Assert.InRange(words, 3, 10);
    }

    [Fact]
    public void Sends_no_empty_answers_back()
    {
        var call = new FunctionCallContent("1", "read_document");
        List<ChatMessage> history = [new(ChatRole.User, "a"), new(ChatRole.Assistant, ""), new(ChatRole.Assistant, [new TextContent("\n\n"), call]), new(ChatRole.Assistant, "fine")];
        var sent = AiClient.Prepare(history, null, new AiProfile { Provider = LLmProviders.Anthropic, Model = "m" }).Messages;
        Assert.Equal("(No answer.)", sent[1].Text);
        Assert.Same(call, Assert.Single(sent[2].Contents));
        Assert.Equal("fine", sent[3].Text);
        Assert.Equal(2, history[2].Contents.Count); // the conversation itself stays as it was
    }

    [Fact]
    public async Task Notices_an_answer_that_breaks_off()
    {
        using var model = new FakeModel(new FakeModel.Reply("Half an answer", BreaksOff: true));
        var profile = new AiProfile { Provider = LLmProviders.Custom, BaseUrl = model.Url, Model = "m" };
        using var client = new AiClient(() => profile);
        var text = "";
        var error = await Assert.ThrowsAnyAsync<Exception>(async () => { await foreach (var update in client.GetStreamingResponseAsync("x")) text += update.Text; });
        Assert.Equal("The provider broke off the answer.", error.Message);
        Assert.Equal("Half an answer", text.Trim());
    }

    [Fact]
    public async Task Follows_the_active_profile_and_says_what_is_missing()
    {
        using var one = new FakeModel(new FakeModel.Reply("one"));
        using var two = new FakeModel(new FakeModel.Reply("two"));
        AiProfile? active = null;
        var client = new AiClient(() => active);
        Assert.Contains("No AI model has been set up", (await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetResponseAsync("hi"))).Message);
        active = Profile(one);
        Assert.Equal("one", (await client.GetResponseAsync("hi")).Text);
        active = Profile(two);
        Assert.Equal("two", (await client.GetResponseAsync("hi")).Text);
        active = new() { Provider = LLmProviders.Anthropic, Model = "x" };
        Assert.Equal("x (Anthropic): Fill in the API key.", (await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetResponseAsync("hi"))).Message);
    }

    [Fact]
    public void Only_claude_gets_a_limit()
    {
        ChatOptions For(LLmProviders provider, int? limit = null) => AiClient.Prepare([], new() { MaxOutputTokens = limit }, new() { Provider = provider }).Options;
        Assert.Equal(32000, For(LLmProviders.Anthropic).MaxOutputTokens);
        Assert.Equal(500, For(LLmProviders.Anthropic, 500).MaxOutputTokens);
        Assert.Null(For(LLmProviders.OpenAi).MaxOutputTokens);
    }
}
