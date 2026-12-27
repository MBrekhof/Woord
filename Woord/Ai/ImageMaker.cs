using System.Net.Http;
using LlmTornado;
using LlmTornado.Code;
using LlmTornado.Images;
using LlmTornado.Images.Models;
using LlmTornado.Images.Models.Google;
using LlmTornado.Images.Vendors.Google;

namespace Woord.Ai;

public enum ImageShape { Square, Landscape, Portrait }

/// <summary>What went wrong, in words that may go to the chat model.</summary>
public sealed class ImageException(string message) : Exception(message);

/// <summary>Has a picture made by the image model of a provider.</summary>
public static class ImageMaker
{
    /// <summary>The providers that LLMTornado can make pictures with. The first model is the one to begin with; the user can type another.</summary>
    public static readonly (LLmProviders Provider, string[] Models)[] Models =
    [
        (LLmProviders.Google, ["gemini-nano-banana-2.1", "gemini-3.1-flash-image", "gemini-3.1-flash-lite-image", "gemini-3-pro-image"]),
        (LLmProviders.OpenAi, ["gpt-image-2.6-flare", "gpt-image-2.6-sunburst", "gpt-image-2.5-flare", "gpt-image-2.5-sunburst"]),
        (LLmProviders.XAi, ["grok-imagine-image-2.0", "grok-imagine-image-quality"])
    ];

    /// <summary>What is still missing, or null when pictures can be made with it.</summary>
    public static string? Problem(AiProfile profile) =>
        !Models.Any(m => m.Provider == profile.Provider) ? "This provider cannot make pictures for Woord."
        : profile.Problem() is { } problem ? problem
        // LLMTornado 3.8.87 sends the others to an address that no longer exists.
        : profile.Provider == LLmProviders.Google && !ImageModelGoogleGemini.IsNativeImageModel(profile.Model) ? "Woord cannot use this model yet. Choose one from the list."
        : null;

    /// <param name="api">Only for tests: with an address of its own.</param>
    public static async Task<byte[]> MakeAsync(AiProfile profile, string description, ImageShape shape, CancellationToken cancellation, TornadoApi? api = null)
    {
        if (Problem(profile) is { } problem) throw new HttpRequestException(problem);
        var request = new ImageGenerationRequest(description)
        {
            Model = new ImageModel(profile.Model, profile.Provider),
            NumOfImages = 1,
            Size = shape switch { ImageShape.Landscape => TornadoImageSizes.Size1536x1024, ImageShape.Portrait => TornadoImageSizes.Size1024x1536, _ => TornadoImageSizes.Size1024x1024 },
            ResponseFormat = TornadoImageResponseFormats.Base64,
            CancellationToken = cancellation
        };
        if (profile.Provider == LLmProviders.OpenAi) request.OutputFormat = ImageOutputFormats.Jpeg; // a PNG makes the document several MB larger
        if (profile.Provider == LLmProviders.Google)
            request.VendorExtensions = new(new ImageGenerationRequestGoogleExtensions
            {
                AspectRatio = shape switch
                {
                    ImageShape.Landscape => ImageGenerationRequestGoogleExtensionsAspectRatios.Landscape3x2,
                    ImageShape.Portrait => ImageGenerationRequestGoogleExtensionsAspectRatios.Portrait2x3,
                    _ => ImageGenerationRequestGoogleExtensionsAspectRatios.Square
                }
            });

        ImageGenerationResult? result;
        try { result = await (api ?? profile.CreateApi()).ImageGenerations.CreateImage(request); }
        catch (Exception) when (cancellation.IsCancellationRequested) { throw new OperationCanceledException(cancellation); }
        catch (OperationCanceledException) { throw new HttpRequestException("The provider took too long to answer."); }
        catch (Exception e) { throw AiClient.Readable(e, profile.ApiKey); }

        // An address is not followed: Woord loads nothing from the web that the user has not chosen.
        if (result?.Data?.FirstOrDefault(d => !string.IsNullOrEmpty(d.Base64))?.Base64 is not { } picture)
            throw new HttpRequestException("The provider made no picture. It may have refused the description.");
        return Checked(picture) ?? throw new HttpRequestException("The provider sent something that is not a picture.");
    }

    static byte[]? Checked(string base64)
    {
        try
        {
            var data = Convert.FromBase64String(base64);
            if (!data.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]) && !data.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF])) return null;
            using var image = Load(data);
            return data;
        }
        catch (Exception e) when (e is FormatException or ArgumentException or OutOfMemoryException or System.Runtime.InteropServices.ExternalException) { return null; } // GDI+ says the oddest things
    }

    /// <summary>A copy, because GDI+ keeps needing the stream of the original.</summary>
    public static Bitmap Load(byte[] data)
    {
        using var stream = new MemoryStream(data);
        using var image = Image.FromStream(stream);
        return new Bitmap(image);
    }
}
