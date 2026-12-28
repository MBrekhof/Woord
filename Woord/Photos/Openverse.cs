using System.Drawing.Imaging;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Woord.Photos;

/// <summary>A photo that was found, with what its credit line needs.</summary>
public sealed record Photo(string Title, string Creator, string License, Uri? LicensePage, Uri? Page, Uri? Picture, Uri? Thumbnail, int Width, int Height)
{
    /// <summary>The credit line in parts, some with a link: "Title" by Creator, CC BY-SA 2.0.</summary>
    public IReadOnlyList<(string Text, Uri? Link)> Credit(bool resized = false)
    {
        var parts = new List<(string, Uri?)> { (Title.Length > 0 ? $"\"{Title}\"" : "Photo", Page) };
        if (Creator.Length > 0) parts.Add(($" by {Creator}", null));
        parts.Add((", ", null));
        parts.Add((License, LicensePage));
        if (resized) parts.Add((", resized", null)); // version 4 of the licences wants to know
        return parts;
    }

    public override string ToString() => string.Concat(Credit().Select(p => p.Text));
}

/// <param name="Left">How many searches are left today, when Openverse says so.</param>
public sealed record Found(IReadOnlyList<Photo> Photos, bool More, int? Left);

/// <summary>What went wrong, in words for the user.</summary>
public sealed class PhotoException(string message) : Exception(message);

/// <summary>
/// Searches openverse.org, without a key, and gets the photo from the site it is on. Every address in the answer was written by others, so nothing goes out
/// over anything but https, and only the photo itself comes from another site.
/// </summary>
public sealed partial class Openverse(HttpMessageHandler? handler = null) : IDisposable
{
    public const int DailySearches = 10;
    const int PageSize = 20, MaxAnswer = 5_000_000, MaxThumbnail = 5_000_000, MaxPicture = 40_000_000;
    const string Host = "api.openverse.org";

    readonly HttpClient client = new(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.All })
    {
        DefaultRequestHeaders = { UserAgent = { new ProductInfoHeaderValue("WordProcessor", "1.0") } }
    };

    /// <summary>Between two pieces of an answer. The timeout of HttpClient itself ends when the headers are there.</summary>
    internal TimeSpan Patience { get; init; } = TimeSpan.FromSeconds(30);

    public void Dispose() => client.Dispose();

    /// <summary>Only photos that may be changed, because Woord can make them smaller, and used at work.</summary>
    public async Task<Found> SearchAsync(string text, int page = 1, CancellationToken cancellation = default)
    {
        var address = new Uri($"https://{Host}/v1/images/?q={Uri.EscapeDataString(text)}&page={page}&page_size={PageSize}&license_type=commercial,modification");
        var (data, headers) = await Get(address, MaxAnswer, 0, cancellation);
        int? left = headers.TryGetValues("x-ratelimit-available-anon_search", out var values) && int.TryParse(values.First(), out var number) ? number : null;
        try
        {
            using var answer = JsonDocument.Parse(data);
            var root = answer.RootElement;
            return new([.. root.GetProperty("results").EnumerateArray().Select(Read).Where(p => p.Picture != null)], root.GetProperty("page_count").GetInt32() > page, left);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { throw new PhotoException("Openverse gave an answer that Woord cannot read."); }
    }

    static Photo Read(JsonElement photo)
    {
        string Raw(string name) => photo.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";
        string Text(string name) => OneLine(Raw(name));
        int Number(string name) => photo.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : 0;
        Uri? Link(string name, bool secure = false) => Uri.TryCreate(Raw(name), UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || !secure && uri.Scheme == Uri.UriSchemeHttp) ? uri : null;
        var (license, version) = (Text("license"), Text("license_version"));
        var name = license switch { "cc0" => "CC0", "pdm" => "Public Domain Mark", _ => $"CC {license.ToUpperInvariant()}" };
        var thumbnail = Link("thumbnail", secure: true);
        return new(Text("title"), Text("creator"), $"{name} {version}".Trim(), Link("license_url"), Link("foreign_landing_url"), Link("url", secure: true),
            thumbnail?.Host == Host ? thumbnail : null, Number("width"), Number("height"));
    }

    /// <summary>Titles and names come from anyone: no line ends, and no characters that turn the direction of the text after them.</summary>
    static string OneLine(string text)
    {
        text = Spaces().Replace(Invisible().Replace(text, ""), " ").Trim();
        return text.Length > 200 ? text[..200].TrimEnd() + "..." : text;
    }

    [GeneratedRegex(@"[\s\x00-\x1F\x7F-\x9F]+")] private static partial Regex Spaces();
    [GeneratedRegex(@"[\u061C\u200E\u200F\u202A-\u202E\u2066-\u2069]")] private static partial Regex Invisible();

    /// <summary>At most this wide and high, or null when it is not there or cannot be read.</summary>
    public async Task<Bitmap?> ThumbnailAsync(Photo photo, Size size, CancellationToken cancellation = default)
    {
        if (photo.Thumbnail == null) return null;
        try
        {
            var (data, _) = await Get(photo.Thumbnail, MaxThumbnail, 0, cancellation);
            return await Task.Run(() => Draw(data, size, out _), cancellation);
        }
        catch (Exception e) when (e is PhotoException or ArgumentException or OutOfMemoryException or System.Runtime.InteropServices.ExternalException) { return null; }
    }

    /// <summary>The photo itself, ready for a document.</summary>
    public async Task<(byte[] Data, bool Resized)> PictureAsync(Photo photo, CancellationToken cancellation = default)
    {
        var (data, _) = await Get(photo.Picture!, MaxPicture, 5, cancellation);
        return await Task.Run(() => Prepare(data), cancellation);
    }

    async Task<(byte[] Data, HttpResponseHeaders Headers)> Get(Uri address, int most, int redirects, CancellationToken stop)
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var cancellation = patience.Token;
        patience.CancelAfter(Patience);
        try
        {
            while (true)
            {
                using var response = await client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancellation);
                if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } next)
                {
                    address = new Uri(address, next);
                    if (redirects-- <= 0 || address.Scheme != Uri.UriSchemeHttps) throw new PhotoException($"{address.Host} sends Woord to another place, where it does not go. Choose another photo.");
                    continue;
                }
                if (response.StatusCode == HttpStatusCode.TooManyRequests) throw new PhotoException(TooMany(address, response.Headers.RetryAfter));
                if (!response.IsSuccessStatusCode) throw new PhotoException($"{address.Host} does not give it ({(int)response.StatusCode}).");
                if (response.Content.Headers.ContentLength > most) throw new PhotoException(TooLarge(most));

                // The length can be missing, or not true.
                using var data = new MemoryStream();
                await using var stream = await response.Content.ReadAsStreamAsync(cancellation);
                var buffer = new byte[81920];
                for (int read; (read = await stream.ReadAsync(buffer, cancellation)) > 0;)
                {
                    if (data.Length + read > most) throw new PhotoException(TooLarge(most));
                    data.Write(buffer, 0, read);
                    patience.CancelAfter(Patience);
                }
                return (data.ToArray(), response.Headers);
            }
        }
        catch (HttpRequestException e) { throw new PhotoException($"{address.Host} cannot be reached. {e.Message}"); }
        catch (Exception e) when (e is IOException or InvalidDataException) { throw new PhotoException($"The connection with {address.Host} was lost."); }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw new PhotoException($"{address.Host} takes too long to answer."); }
    }

    static string TooLarge(int most) => $"It is larger than {most / 1_000_000} MB. Choose another photo.";

    static string TooMany(Uri address, RetryConditionHeaderValue? retry)
    {
        if (address.Host != Host) return $"{address.Host} is too busy. Try again later, or choose another photo.";
        var wait = retry?.Delta ?? retry?.Date - DateTimeOffset.Now;
        var again = wait switch { null => "later", { TotalMinutes: <= 2 } => "in a few minutes", { TotalHours: < 2 } => $"in {wait.Value.TotalMinutes:0} minutes", _ => $"in {wait.Value.TotalHours:0} hours" };
        return $"Openverse allows {DailySearches} searches a day from one internet connection, and those are used up. Try again {again}.";
    }

    // ---------------------------------------------------------------- the picture

    const int MaxSide = 2400, ColorProfile = 0x8773;
    const long MaxPixels = 100_000_000; // a few bytes can hold a picture that fills the memory

    /// <summary>A JPEG that is upright, in ordinary colours and not too large. One that is so already stays as it is.</summary>
    internal static (byte[] Data, bool Resized) Prepare(byte[] data)
    {
        try
        {
            using (var stream = new MemoryStream(data))
            using (var header = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: false))
                if (header.RawFormat.Guid == ImageFormat.Jpeg.Guid && header.PixelFormat is PixelFormat.Format24bppRgb or PixelFormat.Format8bppIndexed && Orientation(header) == 1 && Math.Max(header.Width, header.Height) <= MaxSide
                    && ((ImageFlags)header.Flags & (ImageFlags.ColorSpaceCmyk | ImageFlags.ColorSpaceYcck)) == 0)
                    using (var whole = Ai.ImageMaker.Load(data)) return (data, false); // which also proves that it can be read
            using var drawn = Draw(data, new Size(MaxSide, MaxSide), out var resized);
            using var result = new MemoryStream();
            using var quality = new EncoderParameters(1) { Param = [new EncoderParameter(Encoder.Quality, 90L)] };
            drawn.Save(result, ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid), quality);
            return (result.ToArray(), resized);
        }
        catch (Exception e) when (e is ArgumentException or OutOfMemoryException or System.Runtime.InteropServices.ExternalException) { throw new PhotoException("This photo is in a format that Woord cannot read. Choose another one."); }
    }

    static int Orientation(Image image) => image.PropertyIdList.Contains(0x0112) && image.GetPropertyItem(0x0112)?.Value is [var value, ..] ? value is >= 1 and <= 8 ? value : 1 : 1;

    static Bitmap Draw(byte[] data, Size most, out bool resized)
    {
        using var stream = new MemoryStream(data);
        using var image = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: false); // looks at the size before it reads the rest
        if ((long)image.Width * image.Height > MaxPixels) throw new PhotoException($"This photo has {(long)image.Width * image.Height / 1_000_000} million pixels, more than Woord can handle. Choose another one.");
        var turn = Orientation(image);
        if (turn >= 5) most = new(most.Height, most.Width); // it will lie on its side
        var scale = Math.Min(1.0, Math.Min((double)most.Width / image.Width, (double)most.Height / image.Height));
        resized = scale < 1;
        var result = new Bitmap(Math.Max(1, (int)(image.Width * scale)), Math.Max(1, (int)(image.Height * scale)), PixelFormat.Format24bppRgb);
        try
        {
            using (var graphics = Graphics.FromImage(result))
            {
                graphics.Clear(Color.White); // under what is transparent
                graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                using var edges = new ImageAttributes();
                edges.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY); // or the edges become lighter
                graphics.DrawImage(image, new Rectangle(Point.Empty, result.Size), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, edges);
            }
            result.RotateFlip(turn switch
            {
                2 => RotateFlipType.RotateNoneFlipX, 3 => RotateFlipType.Rotate180FlipNone, 4 => RotateFlipType.RotateNoneFlipY, 5 => RotateFlipType.Rotate90FlipX,
                6 => RotateFlipType.Rotate90FlipNone, 7 => RotateFlipType.Rotate270FlipX, 8 => RotateFlipType.Rotate270FlipNone, _ => RotateFlipType.RotateNoneFlipNone
            });
            // The colours stay as they are, with the profile that says what they mean. GDI+ itself would turn them into those of this screen.
            if (image.PropertyIdList.Contains(ColorProfile) && image.GetPropertyItem(ColorProfile) is { Value: { Length: > 20 } profile } item && profile.AsSpan(16, 4).SequenceEqual("RGB "u8)) result.SetPropertyItem(item);
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }
}
