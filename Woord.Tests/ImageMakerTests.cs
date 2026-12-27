using System.Drawing;
using System.Drawing.Imaging;
using System.Text.Json;
using LlmTornado;
using LlmTornado.Code;
using Woord.Ai;

namespace Woord.Tests;

/// <summary>What goes to the provider of the image model, and what comes back, against a server on this computer.</summary>
public class ImageMakerTests
{
    const string Key = "key-1234567890";

    internal static byte[] Picture(int width = 48, int height = 32, bool png = false, Color? color = null)
    {
        using var bitmap = new Bitmap(width, height);
        using (var graphics = Graphics.FromImage(bitmap)) graphics.Clear(color ?? Color.SteelBlue);
        using var stream = new MemoryStream();
        bitmap.Save(stream, png ? ImageFormat.Png : ImageFormat.Jpeg);
        return stream.ToArray();
    }

    static string Answer(LLmProviders provider, string base64) => provider == LLmProviders.Google
        ? JsonSerializer.Serialize(new { candidates = new[] { new { content = new { parts = new object[] { new { text = "Here it is" }, new { inlineData = new { mimeType = "image/png", data = base64 } } } } } } })
        : JsonSerializer.Serialize(new { created = 1, data = new[] { new { b64_json = base64 } } });

    static AiProfile Profile(LLmProviders provider) => new() { Provider = provider, Model = ImageMaker.Models.First(m => m.Provider == provider).Models[0], ApiKey = Key };

    static Task<byte[]> Make(FakeModel server, LLmProviders provider, ImageShape shape = ImageShape.Landscape, CancellationToken cancellation = default)
    {
        var profile = Profile(provider);
        var api = profile.CreateApi();
        api.ApiUrlFormat = server.Url + "/{1}";
        if (provider == LLmProviders.Google) api.GetProvider(provider).UrlResolver = (_, _, _) => server.Url + "/{0}{1}"; // it does not look at the format
        return ImageMaker.MakeAsync(profile, "A \"calm\" harbour", shape, cancellation, api);
    }

    [Theory]
    [InlineData(LLmProviders.OpenAi, "/v1/images/generations", "\"size\":\"1024x1024\"", "\"size\":\"1536x1024\"", "\"size\":\"1024x1536\"")]
    [InlineData(LLmProviders.XAi, "/v1/images/generations", "\"aspect_ratio\":\"1:1\"", "\"aspect_ratio\":\"3:2\"", "\"aspect_ratio\":\"2:3\"")]
    [InlineData(LLmProviders.Google, "/v1/models/gemini-nano-banana-2.1:generateContent", "\"aspectRatio\":\"1:1\"", "\"aspectRatio\":\"3:2\"", "\"aspectRatio\":\"2:3\"")]
    public async Task Asks_every_provider_for_one_picture(LLmProviders provider, string path, params string[] shapes)
    {
        var picture = Picture(png: true);
        using var server = new FakeModel(_ => new(Raw: Answer(provider, Convert.ToBase64String(picture))));
        foreach (var shape in Enum.GetValues<ImageShape>())
        {
            Assert.Equal(picture, await Make(server, provider, shape));
            var (asked, key, body) = server.Requests[^1];
            Assert.Equal(path, asked);
            Assert.EndsWith(Key, key);
            var json = body!.ToJsonString(new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            Assert.Contains("A \\\"calm\\\" harbour", json);
            Assert.Contains(shapes[(int)shape], json);
            if (provider != LLmProviders.Google) Assert.Equal((Profile(provider).Model, 1), ((string?)body["model"], (int?)body["n"]));
            if (provider == LLmProviders.OpenAi) Assert.Equal("jpeg", (string?)body["output_format"]);
            if (provider == LLmProviders.XAi) Assert.Equal("b64_json", (string?)body["response_format"]);
        }
        Assert.Equal(3, server.Requests.Count);
    }

    [Theory]
    [InlineData(LLmProviders.OpenAi)]
    [InlineData(LLmProviders.XAi)]
    [InlineData(LLmProviders.Google)]
    public async Task Says_what_went_wrong_without_the_key(LLmProviders provider)
    {
        async Task<string> Error(FakeModel.Reply reply)
        {
            using var server = new FakeModel(_ => reply);
            var error = await Assert.ThrowsAnyAsync<Exception>(() => Make(server, provider));
            Assert.DoesNotContain(Key, error.ToString());
            Assert.DoesNotContain("Bearer", error.ToString());
            return error.Message;
        }
        Assert.Equal("Your organization must be verified", await Error(new("Your organization must be verified", Status: 403)));
        Assert.StartsWith("Wrong key: ", await Error(new($"Wrong key: {Key}", Status: 400)));
        Assert.Contains("<html>Bad gateway</html>", await Error(new(Status: 502, Raw: "<html>Bad gateway</html>")));
        const string none = "The provider made no picture. It may have refused the description.", odd = "The provider sent something that is not a picture.";
        Assert.Equal(none, await Error(new(Raw: "{\"data\":[]}")));
        Assert.Equal(none, await Error(new(Raw: "{\"candidates\":[{\"finishReason\":\"IMAGE_SAFETY\"}]}")));
        Assert.Equal(none, await Error(new(Raw: "{\"promptFeedback\":{\"blockReason\":\"PROHIBITED_CONTENT\"}}")));
        foreach (var data in new[] { "no base64!", Convert.ToBase64String("<svg/>"u8), Convert.ToBase64String(Picture()[..40]), Convert.ToBase64String(Picture(png: true)[..20]) })
            Assert.Equal(odd, await Error(new(Raw: Answer(provider, data))));
    }

    [Fact]
    public async Task Does_not_follow_an_address()
    {
        FakeModel? server = null;
        using var own = server = new FakeModel(_ => new(Raw: $"{{\"data\":[{{\"url\":\"{server!.Url}/picture.png\"}}]}}"));
        var error = await Assert.ThrowsAnyAsync<Exception>(() => Make(server, LLmProviders.XAi));
        Assert.StartsWith("The provider made no picture.", error.Message);
        Assert.Single(server.Requests);
    }

    [Fact]
    public async Task Stops_when_asked()
    {
        using var server = new FakeModel(_ => new(DelayPerWord: 20000, Raw: "{}"));
        using var stop = new CancellationTokenSource(300);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Make(server, LLmProviders.OpenAi, cancellation: stop.Token));
        Assert.True(watch.ElapsedMilliseconds < 5000);
    }

    [Fact]
    public void Knows_which_models_it_can_use()
    {
        foreach (var (provider, models) in ImageMaker.Models)
            foreach (var model in models)
                Assert.Null(ImageMaker.Problem(new() { Provider = provider, Model = model, ApiKey = Key }));
        Assert.Equal("Woord cannot use this model yet. Choose one from the list.", ImageMaker.Problem(new() { Provider = LLmProviders.Google, Model = "gemini-nano-banana-3", ApiKey = Key }));
        Assert.Equal("Fill in the API key.", ImageMaker.Problem(new() { Provider = LLmProviders.Google, Model = "gemini-nano-banana-2.1" }));
        Assert.Equal("Choose a model.", ImageMaker.Problem(new() { Provider = LLmProviders.OpenAi, ApiKey = Key }));
        Assert.NotNull(ImageMaker.Problem(new() { Provider = LLmProviders.Anthropic, Model = "x", ApiKey = Key }));
    }

    [Fact]
    public void Settings_keep_the_image_model()
    {
        var folder = Directory.CreateTempSubdirectory("woord");
        try
        {
            var path = Path.Combine(folder.FullName, "settings.json");
            new AppSettings().Save(path);
            Assert.Null(AppSettings.Load(path).ImageProfile);
            AppSettings.Update(s => s.ImageProfile = Profile(LLmProviders.Google), path);
            var profile = AppSettings.Load(path).ImageProfile!;
            Assert.Equal((LLmProviders.Google, "gemini-nano-banana-2.1", Key), (profile.Provider, profile.Model, profile.ApiKey));
        }
        finally { folder.Delete(recursive: true); }
    }
}
