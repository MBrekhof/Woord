using System.Text.Json.Serialization;
using LlmTornado;
using LlmTornado.Code;

namespace Woord.Ai;

/// <summary>One way to reach a language model: a provider, a model and what is needed to get in.</summary>
public sealed class AiProfile
{
    [JsonIgnore] public string Name => $"{(Model == "" ? "New model" : Model)} ({Providers.First(p => p.Provider == Provider).Name.Split(" (")[0]})";
    public LLmProviders Provider { get; set; } = LLmProviders.OpenAi;
    public string Model { get; set; } = "";
    public string ApiKey { get; set; } = "";
    /// <summary>Only for <see cref="LLmProviders.Custom"/>: the address of a server that speaks the OpenAI protocol.</summary>
    public string BaseUrl { get; set; } = "";

    public static readonly (string Name, LLmProviders Provider)[] Providers =
    [
        ("OpenAI", LLmProviders.OpenAi), ("Anthropic", LLmProviders.Anthropic), ("Google", LLmProviders.Google), ("Mistral", LLmProviders.Mistral),
        ("DeepSeek", LLmProviders.DeepSeek), ("Groq", LLmProviders.Groq), ("xAI", LLmProviders.XAi), ("Cohere", LLmProviders.Cohere),
        ("OpenRouter", LLmProviders.OpenRouter), ("Own server (Ollama, LM Studio, ...)", LLmProviders.Custom)
    ];

    public AiProfile Copy() => (AiProfile)MemberwiseClone();

    /// <summary>What is still missing, or null when the profile can be used.</summary>
    public string? Problem(bool needModel = true) => this switch
    {
        { Provider: LLmProviders.Custom } when !Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") =>
            "Fill in the address of the server, for example http://localhost:11434/v1",
        { Provider: not LLmProviders.Custom, ApiKey: "" } => "Fill in the API key.",
        { Model: "" } when needModel => "Choose a model.",
        _ => null
    };

    public TornadoApi CreateApi()
    {
        var api = new TornadoApi(Provider, ApiKey);
        if (Provider == LLmProviders.Custom)
        {
            // The address as OpenAI clients want it, so including /v1. Only a bare host gets that added.
            var url = BaseUrl.TrimEnd('/');
            api.ApiUrlFormat = new Uri(url).AbsolutePath == "/" ? url + "/v1/{1}" : url + "/{1}";
        }
        // LLMTornado 3.8.87 sends two helper properties of its own along with each tool; strict servers refuse unknown fields.
        api.GetProvider(Provider).RequestSerializer = (json, _) =>
        {
            foreach (var tool in json["tools"]?.OfType<Newtonsoft.Json.Linq.JObject>() ?? [])
            {
                tool.Remove("ResolvedName");
                tool.Remove("ResolvedDescription");
            }
        };
        return api;
    }

    /// <summary>The models this key gives access to. Throws when the provider cannot be reached or refuses the key.</summary>
    public async Task<string[]> ModelsAsync(CancellationToken cancellation)
    {
        var result = await CreateApi().Models.GetModelsSafe(Provider, cancellation);
        cancellation.ThrowIfCancellationRequested();
        if (result.Exception != null) throw AiClient.Readable(result.Exception, ApiKey);
        return [.. (result.Data ?? []).Select(m => m.Id).Where(id => !string.IsNullOrEmpty(id)).Distinct().Order(StringComparer.OrdinalIgnoreCase)];
    }
}
