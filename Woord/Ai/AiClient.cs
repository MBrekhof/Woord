using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using LlmTornado.Chat.Models;
using LlmTornado.Code;
using LlmTornado.Microsoft.Extensions.AI;
using Microsoft.Extensions.AI;

namespace Woord.Ai;

/// <summary>
/// The one chat client that DevExpress and the chat panel hold on to. It passes each request to the active profile, so
/// switching the model needs no new registration.
/// </summary>
public sealed partial class AiClient(Func<AiProfile?> active) : IChatClient
{
    /// <summary>Anthropic requires a limit, and LLMTornado's own default of 1024 cuts long answers short.</summary>
    const int AnthropicMaxTokens = 32000;

    public const string NoAnswer = "(No answer.)";

    // ponytail: LLMTornado's adapter drops the thinking blocks between two tool calls, so Claude reasons anew after each
    // one. No error, a little less sharp; write our own adapter on TornadoApi.Chat if that ever shows.
    (IChatClient Client, AiProfile Profile) Inner()
    {
        var profile = active() ?? throw new InvalidOperationException("No AI model has been set up yet. Do that on the AI page, under Settings.");
        if (profile.Problem() is { } problem) throw new InvalidOperationException($"{profile.Name}: {problem}");
        return (new TornadoChatClient(profile.CreateApi(), new ChatModel(profile.Model, profile.Provider)), profile);
    }

    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var (client, profile) = Inner();
        var (prepared, preparedOptions) = Prepare(messages, options, profile);
        try { return await client.GetResponseAsync(prepared, preparedOptions, cancellationToken); }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested) { throw Readable(e, profile.ApiKey); }
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var (client, profile) = Inner();
        var (prepared, preparedOptions) = Prepare(messages, options, profile);
        await using var updates = client.GetStreamingResponseAsync(prepared, preparedOptions, cancellationToken).GetAsyncEnumerator(cancellationToken);
        var finished = false;
        while (true)
        {
            try
            {
                if (!await updates.MoveNextAsync())
                {
                    // LLMTornado passes over an error that comes in halfway. Every provider closes a whole answer with a reason.
                    if (!finished) throw new HttpRequestException("The provider broke off the answer.");
                    yield break;
                }
            }
            catch (Exception e) when (!cancellationToken.IsCancellationRequested) { throw Readable(e, profile.ApiKey); }
            finished |= updates.Current.FinishReason != null;
            yield return updates.Current;
        }
    }

    /// <summary>
    /// Providers answer with JSON when something is wrong; the message in it is the part to read. LLMTornado puts the request behind it with
    /// all its headers, so with the API key. That is why the exception itself does not come along either.
    /// </summary>
    internal static Exception Readable(Exception e, string key = "")
    {
        var text = Request().Replace(e.Message, "");
        if (Message().Matches(text) is [.., var last] && JsonSerializer.Deserialize<string>(last.Groups[1].Value) is { Length: > 0 } said) text = said;
        if (key.Length >= 8) text = text.Replace(key, "***"); // a shorter one is a word for a server of one's own
        return new HttpRequestException(string.IsNullOrWhiteSpace(text) ? "The provider refused the request without saying why." : text.Trim());
    }

    [GeneratedRegex("""\.\s+Request: \{.*""", RegexOptions.Singleline)] private static partial Regex Request();

    [GeneratedRegex("""\"message\"\s*:\s*("(?:[^"\\]|\\.)*")""")] private static partial Regex Message();

    /// <summary>Makes a request that every provider accepts.</summary>
    internal static (List<ChatMessage> Messages, ChatOptions Options) Prepare(IEnumerable<ChatMessage> messages, ChatOptions? options, AiProfile profile)
    {
        var list = messages.ToList();
        options = options?.Clone() ?? new();
        // DevExpress puts system messages before and after the text. Several providers only take one, at the start.
        var system = list.Where(m => m.Role == ChatRole.System).Select(m => m.Text).Prepend(options.Instructions).Where(t => !string.IsNullOrWhiteSpace(t));
        options.Instructions = string.Join("\n\n", system);
        list.RemoveAll(m => m.Role == ChatRole.System);
        // An answer can be empty, or blank before a tool call. Sent back like that, it would make every next request invalid.
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i].Role != ChatRole.Assistant) continue;
            list[i] = list[i].Clone();
            list[i].Contents = [.. list[i].Contents.Where(c => c is not TextContent { Text: var text } || !string.IsNullOrWhiteSpace(text))];
            if (!list[i].Contents.Any(c => c is TextContent or FunctionCallContent)) list[i].Contents.Add(new TextContent(NoAnswer));
        }
        // Current models of several providers refuse these, and nothing in Woord depends on them.
        options.Temperature = options.TopP = null;
        options.TopK = null;
        if (profile.Provider == LLmProviders.Anthropic) options.MaxOutputTokens ??= AnthropicMaxTokens;
        return (list, options);
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => serviceKey == null && serviceType.IsInstanceOfType(this) ? this : null;

    public void Dispose() { }
}
