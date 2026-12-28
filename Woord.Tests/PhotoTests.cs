using System.Drawing;
using System.Drawing.Imaging;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Windows.Forms;
using DevExpress.Office.Services;
using DevExpress.XtraRichEdit;
using DevExpress.XtraRichEdit.API.Native;
using DevExpress.XtraSpreadsheet.Services;
using Woord.Ai;
using Woord.Photos;

namespace Woord.Tests;

/// <summary>Photos from the web: what goes out, what comes back, the window, and the credit line. Nothing here goes to Openverse itself.</summary>
public class PhotoTests
{
    static PhotoTests() => OfficeCharts.Instance.ActivateWinFormsCharts();

    /// <summary>The web, played by the test.</summary>
    sealed class Web(Func<Uri, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public readonly List<HttpRequestMessage> Requests = [];
        public Func<Uri, Task>? Wait;
        public string[] Asked => [.. Requests.Select(r => r.RequestUri!.AbsoluteUri)];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            lock (Requests) Requests.Add(request);
            if (Wait?.Invoke(request.RequestUri!) is { } wait) await wait.WaitAsync(cancellation);
            return answer(request.RequestUri!);
        }
    }

    static HttpResponseMessage Data(byte[] data) => new() { Content = new ByteArrayContent(data) };
    static HttpResponseMessage Redirect(string to) => new(HttpStatusCode.Found) { Headers = { Location = new Uri(to) } };

    static object Item(string title = "Harbour", string? creator = "Jo", string license = "by-sa", string version = "2.0", string url = "https://photos.example/1.jpg", string page = "https://photos.example/1", string? thumbnail = null) => new
    {
        id = "1", title, creator, license, license_version = version, license_url = "https://creativecommons.org/licenses/by-sa/2.0/", url, foreign_landing_url = page,
        thumbnail = thumbnail ?? "https://api.openverse.org/v1/images/1/thumb/", width = 1024, height = (int?)null, filesize = (int?)null
    };

    static HttpResponseMessage Answer(int pages, int? left, params object[] items)
    {
        var response = new HttpResponseMessage { Content = new StringContent(JsonSerializer.Serialize(new { result_count = 240, page_count = pages, page_size = 20, page = 1, results = items })) };
        if (left != null) response.Headers.Add("x-ratelimit-available-anon_search", $"{left}");
        return response;
    }

    static Photo Harbour(string title = "Harbour", string creator = "Jo") =>
        new(title, creator, "CC BY-SA 2.0", new("https://creativecommons.org/licenses/by-sa/2.0/"), new("https://photos.example/1"), new("https://photos.example/1.jpg"), null, 1024, 683);

    static string Wrong(Func<Task> action) => Assert.ThrowsAsync<PhotoException>(action).GetAwaiter().GetResult().Message;

    // ---------------------------------------------------------------- the search

    [Fact]
    public async Task A_search_sends_only_the_words()
    {
        var web = new Web(_ => Answer(12, 7, Item(), Item("A\r\nB\u202Exyz  c", null, "cc0", "1.0", page: "javascript:alert(1)", thumbnail: "https://elsewhere.example/t.jpg"), Item(url: "http://photos.example/2.jpg"), Item(title: "", license: "pdm", version: "1.0")));
        using var openverse = new Openverse(web);
        var found = await openverse.SearchAsync("harbour & dawn", 2);
        var request = Assert.Single(web.Requests);
        Assert.Equal("https://api.openverse.org/v1/images/?q=harbour%20%26%20dawn&page=2&page_size=20&license_type=commercial,modification", request.RequestUri!.AbsoluteUri);
        Assert.Equal("User-Agent: WordProcessor/1.0", request.Headers.ToString().Trim());
        Assert.Equal((3, true, 7), (found.Photos.Count, found.More, found.Left)); // not the one on http
        Assert.Equal(["\"Harbour\" by Jo, CC BY-SA 2.0", "\"A Bxyz c\", CC0 1.0", "Photo by Jo, Public Domain Mark 1.0"], found.Photos.Select(p => p.ToString()));
        Assert.Equal((null, null), (found.Photos[1].Page, found.Photos[1].Thumbnail));
        Assert.Equal((1024, 0), (found.Photos[0].Width, found.Photos[0].Height));
    }

    [Fact]
    public async Task Without_results_or_a_limit()
    {
        using var openverse = new Openverse(new Web(_ => Answer(0, null)));
        var found = await openverse.SearchAsync("xyzzy");
        Assert.Equal((0, false, null), (found.Photos.Count, found.More, found.Left));
    }

    [Fact]
    public void What_goes_wrong_is_said_in_words()
    {
        string Search(Func<Uri, HttpResponseMessage> answer) => Wrong(async () => { using var openverse = new Openverse(new Web(answer)); await openverse.SearchAsync("x"); });
        var full = new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Headers = { { "Retry-After", "36000" } } };
        Assert.Contains("10 searches a day from one internet connection, and those are used up. Try again in 10 hours", Search(_ => full));
        Assert.Contains("Try again later", Search(_ => new(HttpStatusCode.TooManyRequests)));
        Assert.Contains("(403)", Search(_ => new(HttpStatusCode.Forbidden)));
        Assert.Contains("cannot read", Search(_ => new() { Content = new StringContent("<html>Just a moment") }));
        Assert.Contains("cannot read", Search(_ => new() { Content = new StringContent("{}") }));
        Assert.Contains("cannot be reached", Search(_ => throw new HttpRequestException("No such host")));
        Assert.Contains("another place", Search(_ => Redirect("https://elsewhere.example/")));
    }

    // ---------------------------------------------------------------- the photo itself

    static Task<(byte[] Data, bool Resized)> Get(Web web, CancellationToken cancellation = default) => new Openverse(web).PictureAsync(Harbour(), cancellation);

    [Fact]
    public async Task A_photo_is_followed_over_https_only()
    {
        var picture = ImageMakerTests.Picture();
        var web = new Web(u => u.Host == "photos.example" ? Redirect("https://cdn.example/1.jpg") : Data(picture));
        Assert.Equal(picture, (await Get(web)).Data);
        Assert.Equal(["https://photos.example/1.jpg", "https://cdn.example/1.jpg"], web.Asked);

        web = new Web(u => u.Scheme == "https" ? Redirect("http://photos.example/1.jpg") : Data(picture));
        Assert.Contains("another place", Wrong(() => Get(web)));
        Assert.Equal(["https://photos.example/1.jpg"], web.Asked); // the other one never went out

        web = new Web(u => Redirect(u.AbsoluteUri));
        Assert.Contains("another place", Wrong(() => Get(web)));
        Assert.Equal(6, web.Requests.Count);
    }

    /// <summary>Never ends, and does not say how long it is.</summary>
    sealed class Endless : Stream
    {
        public long Given;
        public override int Read(byte[] buffer, int offset, int count) { Given += count; return count; }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => Given; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public void A_photo_that_is_too_large_or_no_photo_is_refused()
    {
        var endless = new Endless();
        Assert.Contains("larger than 40 MB", Wrong(() => Get(new Web(_ => new() { Content = new StreamContent(endless) }))));
        Assert.InRange(endless.Given, 40_000_000, 41_000_000);
        Assert.Contains("larger than 40 MB", Wrong(() => Get(new Web(_ => { var r = Data([1]); r.Content.Headers.ContentLength = 40_000_001; return r; }))));
        Assert.Contains("cannot read", Wrong(() => Get(new Web(_ => Data("<html>"u8.ToArray())))));
        Assert.Contains("cannot read", Wrong(() => Get(new Web(_ => Data(ImageMakerTests.Picture()[..200])))));

        // A PNG of a few bytes that says it is 30,000 by 30,000.
        var bomb = ImageMakerTests.Picture(png: true);
        foreach (var at in new[] { 16, 20 }) System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bomb.AsSpan(at), 30_000);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bomb.AsSpan(29), Crc(bomb.AsSpan(12, 17)));
        Assert.Contains("900 million pixels", Wrong(() => Get(new Web(_ => Data(bomb)))));
    }

    /// <summary>White, with 16 bits per colour.</summary>
    static byte[] DeepPng(int width, int height)
    {
        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        void Chunk(string name, byte[] data)
        {
            var number = new byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
            png.Write(number);
            byte[] body = [.. System.Text.Encoding.ASCII.GetBytes(name), .. data];
            png.Write(body);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(number, Crc(body));
            png.Write(number);
        }
        Chunk("IHDR", [0, 0, 0, (byte)width, 0, 0, 0, (byte)height, 16, 2, 0, 0, 0]);
        using var packed = new MemoryStream();
        using (var zip = new System.IO.Compression.ZLibStream(packed, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
            for (var y = 0; y < height; y++) zip.Write([0, .. Enumerable.Repeat((byte)255, width * 6)]);
        Chunk("IDAT", packed.ToArray());
        Chunk("IEND", []);
        return png.ToArray();
    }

    static uint Crc(ReadOnlySpan<byte> data)
    {
        var crc = uint.MaxValue;
        foreach (var b in data)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xEDB88320 : crc >> 1;
        }
        return ~crc;
    }

    /// <summary>Red and blue above green and black, saved with a turn in its EXIF.</summary>
    static byte[] Turned(byte orientation, int width = 60, int height = 40)
    {
        using var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(Color.Red);
            graphics.FillRectangle(Brushes.Blue, width / 2, 0, width / 2, height / 2);
            graphics.FillRectangle(Brushes.Lime, 0, height / 2, width / 2, height / 2);
            graphics.FillRectangle(Brushes.Black, width / 2, height / 2, width / 2, height / 2);
        }
        var item = (PropertyItem)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(PropertyItem));
        (item.Id, item.Type, item.Len, item.Value) = (0x0112, 3, 2, [orientation, 0]);
        bitmap.SetPropertyItem(item);
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Jpeg);
        return stream.ToArray();
    }

    static string Look(byte[] data)
    {
        using var image = ImageMaker.Load(data);
        string At(int x, int y) => image.GetPixel(x, y) is var c && c.R > 200 && c.G > 200 && c.B > 200 ? "white" : c.R > 150 ? "red" : c.G > 150 ? "green" : c.B > 150 ? "blue" : "black";
        return $"{image.Width}x{image.Height} {At(3, 3)} {At(image.Width - 4, 3)}";
    }

    [Theory]
    [InlineData(1, "60x40 red blue"), InlineData(2, "60x40 blue red"), InlineData(3, "60x40 black green"), InlineData(4, "60x40 green black"), InlineData(5, "40x60 red green"), InlineData(6, "40x60 green red"), InlineData(7, "40x60 black blue"), InlineData(8, "40x60 blue black")]
    public void A_photo_is_put_upright(byte orientation, string expected)
    {
        var data = Turned(orientation);
        var (result, resized) = Openverse.Prepare(data);
        Assert.Equal((expected, false), (Look(result), resized));
        Assert.Equal(orientation == 1, result == data); // untouched when nothing has to change
        using var image = Image.FromStream(new MemoryStream(result));
        Assert.Equal(orientation == 1, image.PropertyIdList.Contains(0x0112)); // or Word turns it again
    }

    [Fact]
    public void A_large_photo_becomes_smaller_and_a_transparent_one_white()
    {
        var (data, resized) = Openverse.Prepare(Turned(6, 4800, 2400));
        Assert.Equal(("1200x2400 green red", true), (Look(data), resized));

        foreach (var format in new[] { PixelFormat.Format32bppArgb, PixelFormat.Format8bppIndexed })
        {
            using var bitmap = new Bitmap(50, 50, format);
            if (format == PixelFormat.Format8bppIndexed) { var palette = bitmap.Palette; palette.Entries[0] = Color.White; bitmap.Palette = palette; }
            using var stream = new MemoryStream();
            bitmap.Save(stream, ImageFormat.Png);
            (data, resized) = Openverse.Prepare(stream.ToArray());
            Assert.Equal((format, "50x50 white white", false), (format, Look(data), resized));
            Assert.Equal(0xFF, data[0]); // a JPEG
        }
        Assert.Equal("20x10 white white", Look(Openverse.Prepare(DeepPng(20, 10)).Data));
    }

    static byte[] WithProfile(byte[] jpeg, byte[] profile) =>
        // After the first two bytes: FF E2, the length, the name, part 1 of 1, and the profile.
        [.. jpeg[..2], 0xFF, 0xE2, (byte)((profile.Length + 16) >> 8), (byte)(profile.Length + 16), .. "ICC_PROFILE\0"u8, 1, 1, .. profile, .. jpeg[2..]];

    [Fact]
    public void Colours_keep_their_profile_and_a_grey_photo_stays()
    {
        var profile = File.ReadAllBytes(Path.Combine(Environment.SystemDirectory, @"spool\drivers\color\sRGB Color Space Profile.icm"));
        var (data, resized) = Openverse.Prepare(WithProfile(Turned(1, 3000, 100), profile));
        using var image = Image.FromStream(new MemoryStream(data));
        Assert.Equal((2400, true), (image.Width, resized));
        Assert.Equal(profile, image.GetPropertyItem(0x8773)!.Value);

        var grey = Convert.FromBase64String("/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDABALDA4MChAODQ4SERATGCgaGBYWGDEjJR0oOjM9PDkzODdASFxOQERXRTc4UG1RV19iZ2hnPk1xeXBkeFxlZ2P/wAALCAAKABQBAREA/8QAFQABAQAAAAAAAAAAAAAAAAAAAAb/xAAUEAEAAAAAAAAAAAAAAAAAAAAA/9oACAEBAAA/AKQAH//Z"); // GDI+ cannot make one
        Assert.Same(grey, Openverse.Prepare(grey).Data);
    }

    [Fact]
    public async Task Long_addresses_stay_whole()
    {
        var name = new string('x', 300);
        using var openverse = new Openverse(new Web(_ => Answer(1, 5, Item(title: name, url: $"https://photos.example/{name}.jpg", page: $"https://photos.example/{name}"))));
        var photo = Assert.Single((await openverse.SearchAsync("x")).Photos);
        Assert.Equal(($"https://photos.example/{name}.jpg", $"https://photos.example/{name}", name[..200] + "..."), (photo.Picture!.AbsoluteUri, photo.Page!.AbsoluteUri, photo.Title));
    }

    /// <summary>Gives a few bytes, and then nothing any more.</summary>
    sealed class Stalled : MemoryStream
    {
        int reads;
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellation = default)
        {
            if (reads++ == 0) return 10;
            await Task.Delay(Timeout.Infinite, cancellation);
            return 0;
        }
    }

    [Fact]
    public async Task A_site_that_stops_sending_is_given_up()
    {
        using var openverse = new Openverse(new Web(_ => new() { Content = new StreamContent(new Stalled()) })) { Patience = TimeSpan.FromMilliseconds(200) };
        Assert.Contains("takes too long", Wrong(() => openverse.PictureAsync(Harbour())));
        using var stop = new CancellationTokenSource(50);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Get(new Web(_ => new() { Content = new StreamContent(new Stalled()) }), stop.Token));
    }

    // ---------------------------------------------------------------- in the document

    static string Read(RichEditControl editor) => string.Join("|", editor.Document.Paragraphs.Select(p =>
        (p.OutlineLevel > 0 ? "# " : p.IsInList ? "- " : "") + editor.Document.GetText(p.Range, new DevExpress.XtraRichEdit.Export.PlainTextDocumentExporterOptions { ExportBulletsAndNumbering = false }).Trim() + string.Concat(editor.Document.Shapes.Get(p.Range).Select(_ => "[picture]"))));

    static void Insert(RichEditControl editor, Photo? photo = null, bool resized = false) => new DocumentTools(editor, () => null).InsertPhoto(photo ?? Harbour(), ImageMakerTests.Picture(1024, 683), resized);

    [Fact]
    public void A_photo_comes_with_its_credit_line_in_one_step() => DocumentToolsTests.With("First\r\nItem\r\nSee this\r\n", async (editor, call) =>
    {
        var document = editor.Document;
        call("replace_text", new { find = "Item", replacement = "- Item" });
        // Links further on stay as they are, also one to a place in the document.
        document.Hyperlinks.Create(document.Paragraphs[2].Range.Start, 3).NavigateUri = "https://old.example/";
        document.Bookmarks.Create(document.Paragraphs[0].Range, "top");
        document.Hyperlinks.Create(document.FindAll("this", SearchOptions.None).Single()).Anchor = "top";
        Assert.Equal(2, document.Hyperlinks.Count);
        const string start = "First|- Item|See this|", credit = "\"Harbour\" by Jo, CC BY-SA 2.0";
        Assert.Equal(start, Read(editor));
        foreach (var (at, resized, expected) in new[]
        {
            (0, false, $"First|[picture]|{credit}|- Item|See this|"),
            (1, true, $"First|- Item|[picture]|{credit}, resized|See this|"),
            (3, false, $"First|- Item|See this|[picture]|{credit}")
        })
        {
            editor.ClearUndo();
            document.CaretPosition = document.Paragraphs[at].Range.Start;
            Insert(editor, resized: resized);
            Assert.Equal(expected, Read(editor));
            Assert.Equal(["\"Harbour\" https://photos.example/1", "CC BY-SA 2.0 https://creativecommons.org/licenses/by-sa/2.0/", "See https://old.example/", "this top"],
                document.Hyperlinks.Select(h => $"{document.GetText(h.Range)} {h.NavigateUri}{h.Anchor}").Order());
            var picture = Assert.Single(document.Shapes);
            Assert.Equal("Harbour", picture.AltText);
            Assert.True(document.Paragraphs.Get(picture.Range.Start).KeepWithNext);
            var line = document.FindAll("by Jo", SearchOptions.None).Single();
            foreach (var range in document.Hyperlinks.Where(h => h.NavigateUri.Contains("creative") || h.NavigateUri.Contains("photos")).Select(h => h.Range).Append(line))
            {
                var characters = document.BeginUpdateCharacters(range);
                var size = characters.FontSize;
                document.EndUpdateCharacters(characters);
                Assert.Equal(8f, size);
            }
            editor.Undo();
            Assert.Equal((start, false), (Read(editor), editor.CanUndo));
        }
    });

    [Fact]
    public void Markup_in_a_title_stays_text() => DocumentToolsTests.With("", async (editor, _) =>
    {
        Insert(editor, Harbour("<img src=\"https://spy.example/x.png\"> **b** {{Name}}", "[me](https://spy.example)"));
        Assert.Contains("\"<img src=\"https://spy.example/x.png\"> **b** {{Name}}\" by [me](https://spy.example), CC", Read(editor));
        Assert.Equal((1, 2, 2), (editor.Document.Shapes.Count, editor.Document.Hyperlinks.Count, editor.Document.Fields.Count));
    });

    [Fact]
    public void A_cell_gets_a_photo_and_a_header_or_a_protected_document_does_not() => DocumentToolsTests.With("Text", async (editor, _) =>
    {
        var (document, tools) = (editor.Document, new DocumentTools(editor, () => null));
        var table = document.Tables.Create(document.AppendText("\r\n").End, 2, 2);
        document.CaretPosition = table[1, 1].Range.Start;
        Assert.Null(tools.PhotoProblem());
        Insert(editor);
        table = Assert.Single(document.Tables);
        Assert.Equal((2, 2, 1), (table.Rows.Count, table.Rows[1].Cells.Count, document.Shapes.Get(table[1, 1].Range).Count));
        Assert.Equal(2, document.Hyperlinks.Get(table[1, 1].Range).Count);

        document.Protect("secret");
        Assert.Contains("cannot be changed", tools.PhotoProblem());
        document.Unprotect();
        editor.CreateCommand(DevExpress.XtraRichEdit.Commands.RichEditCommandId.EditPageHeader).Execute();
        Assert.Contains("header", tools.PhotoProblem());
    });

    [Fact]
    public void A_user_who_tracks_changes_can_reject_it() => DocumentToolsTests.With("First\r\nHead\r\nLast", async (editor, call) =>
    {
        var document = editor.Document;
        call("replace_text", new { find = "Head", replacement = "- a\n- b" });
        document.Delete(document.CreateRange(document.Paragraphs[2].Range.Start, 1)); // an empty list item
        const string start = "First|- a|- |Last";
        Assert.Equal(start, Read(editor));
        document.TrackChanges.Enabled = true;
        foreach (var at in new[] { 0, 1, 2, 3 })
        {
            document.CaretPosition = document.Paragraphs[at].Range.Start;
            Insert(editor);
            Assert.Contains("by Jo, CC BY-SA 2.0", Read(editor));
            document.Revisions.RejectAll();
            Assert.Equal((at, start), (at, Read(editor)));
            Assert.Empty(document.Shapes);
            Assert.Empty(document.Hyperlinks);
        }
        Insert(editor);
        document.Revisions.AcceptAll();
        Assert.Equal((1, 2), (document.Shapes.Count, document.Hyperlinks.Count));
    });

    [Fact]
    public void An_empty_heading_or_list_item_comes_back_after_reject() => DocumentToolsTests.With("First\r\nHead\r\nLast", async (editor, call) =>
    {
        var document = editor.Document;
        call("replace_text", new { find = "Head", replacement = "## a\n- b" });
        foreach (var at in new[] { 1, 2 }) document.Delete(document.CreateRange(document.Paragraphs[at].Range.Start, 1));
        const string start = "First|# |- |Last";
        Assert.Equal(start, Read(editor));
        document.TrackChanges.Enabled = true;
        var data = new System.Data.DataTable { Columns = { "Name" }, Rows = { { "Ann" } } };
        foreach (var at in new[] { 1, 2 })
            foreach (var insert in new Action[]
            {
                () => Insert(editor),
                () => Assert.True(new DocumentTools(editor, () => null).InsertTable(data, 10)),
                () => Assert.Contains("Inserted", call("insert_chart", new { type = "pie", title = "T", data = "|A|B|\n|x|1|" }))
            })
            {
                document.CaretPosition = document.Paragraphs[at].Range.Start;
                insert();
                Assert.NotEqual(start, Read(editor));
                document.Revisions.RejectAll();
                Assert.Equal((at, start), (at, Read(editor)));
            }
    });

    // ---------------------------------------------------------------- the window

    static void Pump(Func<bool> until)
    {
        for (var tries = 0; !until(); tries++)
        {
            Assert.True(tries < 1000, "It takes too long");
            Application.DoEvents();
            Thread.Sleep(10);
        }
    }

    [Fact]
    public void The_window_searches_only_when_asked_and_keeps_its_photos() => DocumentToolsTests.With("", async (_, _) =>
    {
        var (wait, limit, fail) = (new Dictionary<string, TaskCompletionSource>(), false, false);
        var web = new Web(u =>
            u.AbsolutePath.EndsWith("/thumb/") ? Data(ImageMakerTests.Picture(600, 400))
            : u.Host != "api.openverse.org" ? fail ? new(HttpStatusCode.NotFound) : Data(ImageMakerTests.Picture(1024, 683))
            : limit ? new(HttpStatusCode.TooManyRequests)
            : Answer(2, u.Query.Contains("page=1") ? 5 : 0, [.. Enumerable.Range(1, 3).Select(i => Item($"Photo & {i} {u.Query[3..6]}"))]));
        web.Wait = _ => Task.Delay(30);
        using var form = new PhotoForm(new Openverse(web));
        form.Show();
        var items = form.gallery.Gallery.Groups[0].Items;
        string[] Titles() => [.. items.Cast<DevExpress.XtraBars.Ribbon.GalleryItem>().Select(i => i.Caption)];
        void Ready() => Pump(() => form.search.Enabled);
        Application.DoEvents();
        Assert.True(form.Bounds.Contains(form.cancel.RectangleToScreen(form.cancel.ClientRectangle)), $"{form.Bounds} client {form.ClientSize} cancel {form.cancel.RectangleToScreen(form.cancel.ClientRectangle)}");
        form.search.PerformClick(); // nothing filled in
        Assert.Empty(web.Requests);
        Assert.Equal((false, false), (form.more.Enabled, form.insert.Enabled));

        form.query.Text = "harbour";
        form.search.PerformClick();
        Assert.False(form.search.Enabled);
        Assert.True(form.query.Contains(form.ActiveControl)); // so that another Enter is not a Stop
        Ready();
        Assert.Equal((form.gallery, form.insert), (form.ActiveControl, form.AcceptButton)); // and not another search
        Assert.Equal(["Photo & 1 har", "Photo & 2 har", "Photo & 3 har"], Titles());
        Assert.Equal("3 photos. Searches left today: 5.", form.status.Text);
        Pump(() => items.Cast<DevExpress.XtraBars.Ribbon.GalleryItem>().All(i => i.ImageOptions.Image != null));
        Assert.True(items[0].ImageOptions.Image.Width <= form.gallery.Gallery.ImageSize.Width);
        Assert.False(form.insert.Enabled);

        // More of the search on show, whatever is in the box by now.
        form.query.Text = "boat";
        form.more.PerformClick();
        Ready();
        Assert.Contains("q=harbour&page=2", web.Asked.Last(a => a.Contains("?q=")));
        Assert.Equal((6, false), (items.Count, form.more.Enabled)); // no searches left

        // Someone else used them up: the photos stay, and can still be inserted.
        limit = true;
        form.search.PerformClick();
        Ready();
        Assert.Equal(6, items.Count);
        Assert.Contains("used up", form.status.Text);
        form.gallery.Gallery.SetItemCheck(items[1], true, true);
        Assert.StartsWith("\"Photo & 2 har\" by Jo, CC BY-SA 2.0", form.about.Text);
        Assert.Equal((true, true), (form.insert.Enabled, form.page.Visible));

        // A photo that is gone, and one that the user stops.
        fail = true;
        form.insert.PerformClick();
        Ready();
        Assert.Contains("(404)", form.status.Text);
        Assert.Equal(DialogResult.None, form.DialogResult);
        fail = false;
        web.Wait = _ => new TaskCompletionSource().Task;
        form.insert.PerformClick();
        Assert.Equal("Stop", form.cancel.Text);
        form.cancel.PerformClick();
        Ready();
        Assert.Equal(("Stopped.", "Cancel", true, 6), (form.status.Text, form.cancel.Text, form.Visible, items.Count));
        Assert.NotSame(form.cancel, form.ActiveControl);

        web.Wait = null;
        form.insert.PerformClick();
        Pump(() => form.Result != null);
        Assert.Equal((DialogResult.OK, "Photo & 2 har", false), (form.DialogResult, form.Result!.Value.Photo.Title, form.Result.Value.Resized));
    });

    [Fact]
    public void Thumbnails_of_an_old_search_do_not_come_back() => DocumentToolsTests.With("", async (_, _) =>
    {
        var old = new TaskCompletionSource();
        var (search, none) = (0, false);
        var web = new Web(u => u.AbsolutePath.EndsWith("/thumb/") ? none ? new(HttpStatusCode.FailedDependency) : Data(ImageMakerTests.Picture()) : Answer(1, 5, Item($"Search {++search}")));
        web.Wait = u => u.AbsolutePath.EndsWith("/thumb/") && search == 1 ? old.Task : Task.CompletedTask;
        using (var form = new PhotoForm(new Openverse(web)))
        {
            form.Show();
            var items = form.gallery.Gallery.Groups[0].Items;
            foreach (var word in new[] { "one", "two" })
            {
                form.query.Text = word;
                form.search.PerformClick();
                Pump(() => form.search.Enabled);
            }
            old.SetResult();
            Pump(() => items[0].ImageOptions.Image != null);
            Assert.Equal((1, "Search 2"), (items.Count, items[0].Caption));
            none = true;
            form.search.PerformClick();
            Pump(() => items[0].Caption == "No preview: Search 3");

            // Closing while something runs.
            web.Wait = _ => new TaskCompletionSource().Task;
            form.search.PerformClick();
            form.Close();
        }
        for (var i = 0; i < 20; i++) { Application.DoEvents(); Thread.Sleep(10); }
    });
}
