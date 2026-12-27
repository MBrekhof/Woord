using System.Drawing;
using DevExpress.XtraRichEdit;
using DevExpress.XtraRichEdit.API.Native;
using LlmTornado.Code;
using Woord.Ai;
using Shape = DevExpress.XtraRichEdit.API.Native.Shape;

namespace Woord.Tests;

/// <summary>The tool that puts a picture in the document, as the model calls it. The window is played by the test.</summary>
public class ImageToolTests
{
    sealed class Window
    {
        public readonly List<(string Description, ImageShape Shape)> Asked = [];
        public Func<MadeImage?> Answer = () => new(ImageMakerTests.Picture(1536, 1024), "A harbour");
        public MadeImage? Ask(string description, ImageShape shape, CancellationToken cancellation)
        {
            Asked.Add((description, shape));
            return Answer();
        }
    }

    static void With(string text, Func<RichEditControl, Func<string, object?, string>, Window, Task> test)
    {
        var window = new Window();
        DocumentToolsTests.With(text, (editor, call) => test(editor, call, window), image: window.Ask);
    }

    static string Read(RichEditControl editor) => string.Join("|", editor.Document.Paragraphs.Select(p =>
        (p.OutlineLevel > 0 ? "# " : p.IsInList ? "- " : "") + editor.Document.GetText(p.Range, new DevExpress.XtraRichEdit.Export.PlainTextDocumentExporterOptions { ExportBulletsAndNumbering = false }).Trim() + string.Concat(editor.Document.Shapes.Get(p.Range).Select(_ => "[picture]"))));

    static Shape Picture(RichEditControl editor) => Assert.Single(editor.Document.Shapes);

    [Fact]
    public void Goes_where_it_is_asked_in_one_step() => With("Head\r\nItem\r\n\r\nLast", async (editor, call, window) =>
    {
        var document = editor.Document;
        call("replace_text", new { find = "Head", replacement = "# Head" });
        call("replace_text", new { find = "Item", replacement = "- Item" });
        document.Paragraphs[3].LineSpacingType = ParagraphLineSpacing.Exactly;
        document.Paragraphs[3].LineSpacing = 40;
        const string start = "# Head|- Item||Last", description = "A harbour";
        void Insert(object where, string expected)
        {
            editor.ClearUndo();
            editor.Modified = false;
            Assert.Equal("Inserted.", call("insert_image", where));
            Assert.Equal(expected, Read(editor));
            Assert.True(editor.Modified);
            var paragraph = document.Paragraphs.Get(Picture(editor).Range.Start);
            Assert.Equal((ParagraphLineSpacing.Single, 0, false), (paragraph.LineSpacingType, paragraph.OutlineLevel, paragraph.IsInList));
            editor.Undo();
            Assert.Equal(start, Read(editor));
            Assert.False(editor.CanUndo);
            editor.Redo();
            Assert.Equal((expected, "A harbour"), (Read(editor), Picture(editor).AltText));
            editor.Undo();
        }
        Insert(new { description, after = "Head" }, "# Head|[picture]|- Item||Last");
        Insert(new { description, after = "Item" }, "# Head|- Item|[picture]||Last");
        Insert(new { description, at_end = true }, "# Head|- Item||Last|[picture]");
        document.CaretPosition = document.CreatePosition(2);
        Insert(new { description }, "# Head|[picture]|- Item||Last");
        document.CaretPosition = document.Paragraphs[2].Range.Start;
        Insert(new { description }, "# Head|- Item|[picture]|Last");
    });

    [Theory]
    [InlineData(ImageShape.Landscape, 1536, 1024)]
    [InlineData(ImageShape.Portrait, 1024, 1536)]
    [InlineData(ImageShape.Square, 1024, 1024)]
    public void Fits_the_text_and_half_the_page(ImageShape shape, int width, int height) => With("One.", async (editor, call, window) =>
    {
        window.Answer = () => new(ImageMakerTests.Picture(width, height), "A harbour");
        var section = editor.Document.Sections[0];
        (section.Page.Width, section.Page.Height) = (section.Margins.Left + section.Margins.Right + 1500, section.Margins.Top + section.Margins.Bottom + 2400);
        Assert.Equal("Inserted.", call("insert_image", new { description = "x", shape = $" {shape} ".ToLowerInvariant() }));
        Assert.Equal(("x", shape), Assert.Single(window.Asked));
        var size = Picture(editor).Size;
        var expected = shape switch { ImageShape.Landscape => (1500, 1000), ImageShape.Portrait => (800, 1200), _ => (1200, 1200) };
        Assert.Equal(expected, ((int)Math.Round(size.Width), (int)Math.Round(size.Height)));
        // on a page on its side: 2400 wide, 1500 high
        editor.Undo();
        section.Page.Landscape = true;
        Assert.Equal("Inserted.", call("insert_image", new { description = "x" }));
        size = Picture(editor).Size;
        Assert.Equal(shape switch { ImageShape.Landscape => (1125, 750), ImageShape.Portrait => (500, 750), _ => (750, 750) }, ((int)Math.Round(size.Width), (int)Math.Round(size.Height)));
        editor.Undo();
        section.Page.Landscape = false;
        // in the columns of the ribbon, and in columns of their own
        new DevExpress.XtraRichEdit.Commands.SetSectionTwoColumnsCommand(editor).Execute();
        var gap = section.Columns.GetColumns()[0].Spacing;
        Assert.Equal("Inserted.", call("insert_image", new { description = "x" }));
        Assert.Equal((int)Math.Round((1500 - gap) / 2), (int)Math.Round(Picture(editor).Size.Width));
        editor.Undo();
        var columns = section.Columns.CreateUniformColumns(section.Page, 100, 2);
        foreach (var column in columns) column.Width = 600;
        section.Columns.SetColumns(columns);
        Assert.Equal("Inserted.", call("insert_image", new { description = "x" }));
        Assert.Equal(600, (int)Math.Round(Picture(editor).Size.Width));
    });

    [Fact]
    public void Is_in_the_saved_document() => With("One.", async (editor, call, window) =>
    {
        var picture = window.Answer()!;
        call("insert_image", new { description = "x", after = "One." });
        using var stream = new MemoryStream();
        editor.SaveDocument(stream, DocumentFormat.OpenXml);
        stream.Position = 0;
        using var other = new RichEditDocumentServer();
        other.LoadDocument(stream, DocumentFormat.OpenXml);
        Assert.Equal("A harbour", Assert.Single(other.Document.Shapes).AltText);
        using var zip = new System.IO.Compression.ZipArchive(stream);
        using var media = Assert.Single(zip.Entries, e => e.FullName.Contains("media/")).Open();
        using var saved = new MemoryStream();
        media.CopyTo(saved);
        Assert.Equal(picture.Data, saved.ToArray());
    });

    [Fact]
    public void Keeps_the_theme_of_the_document() => With("One.", async (editor, call, window) =>
    {
        static string Theme(Stream docx)
        {
            docx.Position = 0;
            using var zip = new System.IO.Compression.ZipArchive(docx, System.IO.Compression.ZipArchiveMode.Read, leaveOpen: true);
            using var reader = new StreamReader(Assert.Single(zip.Entries, e => e.FullName.Contains("theme/theme")).Open());
            return reader.ReadToEnd();
        }
        MemoryStream Save()
        {
            var stream = new MemoryStream();
            editor.SaveDocument(stream, DocumentFormat.OpenXml);
            return stream;
        }
        // a theme of someone else
        using var file = Save();
        var plain = Theme(file);
        var accent = System.Text.RegularExpressions.Regex.Match(plain, "<a:accent1>.*?val=\"([0-9A-F]{6})\"").Groups[1].Value;
        Assert.NotEqual("", accent);
        using (var zip = new System.IO.Compression.ZipArchive(file, System.IO.Compression.ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = zip.Entries.Single(e => e.FullName.Contains("theme/theme"));
            var name = entry.FullName;
            entry.Delete();
            using var writer = new StreamWriter(zip.CreateEntry(name).Open());
            writer.Write(plain.Replace(accent, "ABCDEF"));
        }
        file.Position = 0;
        editor.LoadDocument(file, DocumentFormat.OpenXml);
        using var before = Save();
        Assert.Contains("ABCDEF", Theme(before));
        Assert.Equal("Inserted.", call("insert_image", new { description = "x", at_end = true }));
        using var after = Save();
        Assert.Equal(Theme(before), Theme(after));
    });

    [Fact]
    public void Stopped_from_outside_is_not_the_choice_of_the_user() => DocumentToolsTests.With("One.", async (editor, call) =>
    {
        using var stop = new CancellationTokenSource();
        var tool = new DocumentTools(editor, () => null, (_, _, _) => { stop.Cancel(); return null; }).Functions().Single(f => f.Name == "insert_image");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await tool.InvokeAsync(new(new Dictionary<string, object?> { ["description"] = "x" }), stop.Token));
    });

    [Fact]
    public void Refuses_before_the_window_opens() => With("One.\r\nOne.", async (editor, call, window) =>
    {
        const string description = "A harbour";
        Assert.StartsWith("Error: the shape", call("insert_image", new { description, shape = "round" }));
        Assert.StartsWith("Error: the shape", call("insert_image", new { description, shape = "7" }));
        Assert.StartsWith("Error: the description is empty", call("insert_image", new { description = " " }));
        Assert.StartsWith("Error: the description has 2001 characters", call("insert_image", new { description = new string('x', 2001) }));
        Assert.Equal("Error: the text to insert after is not in the document.", call("insert_image", new { description, after = "Nowhere" }));
        Assert.Contains("occurs 2 times", call("insert_image", new { description, after = "One." }));
        var header = editor.Document.Sections[0].BeginUpdateHeader();
        header.AppendText("x");
        editor.Document.Sections[0].EndUpdateHeader(header);
        editor.Document.ChangeActiveDocument(header);
        Assert.Equal("Error: The cursor is in a header, footer or text box, where a picture cannot go. Use after or at_end.", call("insert_image", new { description }));
        editor.Document.ChangeActiveDocument(editor.Document);
        editor.ReadOnly = true;
        Assert.Equal("Error: the document cannot be changed right now.", call("insert_image", new { description }));
        Assert.Empty(window.Asked);
    });

    [Fact]
    public void Leaves_the_document_alone_without_a_picture() => With("One.", async (editor, call, window) =>
    {
        editor.Modified = false;
        string Answer(Func<MadeImage?> answer)
        {
            window.Answer = answer;
            return call("insert_image", new { description = "x", after = "One." });
        }
        Assert.StartsWith("The user closed the window without a picture.", Answer(() => null));
        Assert.Equal("Error: No image model.", Answer(() => throw new ImageException("No image model.")));
        // What an unexpected exception says stays here: it could hold anything.
        Assert.Equal("Error: that did not work (InvalidOperationException). Read the document before you go on.", Answer(() => throw new InvalidOperationException("Bearer key-123")));
        Assert.StartsWith("Error: that did not work", Answer(() => new([1, 2, 3], "x")));
        Assert.Equal(("One.", false, false), (Read(editor), editor.CanUndo, editor.Modified));
        // What changed while the window was open
        Assert.Equal("Error: the text to insert after is not in the document.", Answer(() => { editor.Document.Text = "Two."; return new(ImageMakerTests.Picture(), "x"); }));
        window.Answer = () => { editor.ReadOnly = true; return new(ImageMakerTests.Picture(), "x"); };
        Assert.Equal("Error: the document cannot be changed right now.", call("insert_image", new { description = "x" }));
        Assert.Equal("Two.", Read(editor));
    });

    [Fact]
    public void Is_only_there_with_an_image_model() => DocumentToolsTests.With("", async (editor, call) =>
        Assert.DoesNotContain(new DocumentTools(editor, () => null).Functions(), f => f.Name == "insert_image"));
}

/// <summary>The windows for the picture and for the image model.</summary>
public class ImageFormTests
{
    /// <summary>One request, that the test answers when it wants.</summary>
    sealed record Request(string Description, ImageShape Shape, CancellationToken Cancellation, TaskCompletionSource<byte[]> Answer);

    static void With(string text, Func<ImageForm, List<Request>, Task> test)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            List<Request> requests = [];
            using var form = new ImageForm(text, ImageShape.Portrait, "some-model (Google)", (d, s, c) =>
            {
                requests.Add(new(d, s, c, new()));
                return requests[^1].Answer.Task;
            }) { ShowInTaskbar = false, Opacity = 0 };
            form.Shown += async (_, _) =>
            {
                try { await test(form, requests); }
                catch (Exception e) { failure = e; }
                form.Close();
            };
            Application.Run(form);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) throw new Exception(failure.Message, failure);
    }

    static (string Make, bool Insert) Buttons(ImageForm form) => (form.make.Text, form.insert.Enabled);

    static void IsResult(ImageForm form, byte[] data, string description)
    {
        Assert.Equal(data, form.Result!.Data);
        Assert.Equal(description, form.Result.Description);
    }

    static byte[] Red => ImageMakerTests.Picture(color: Color.Red);
    static byte[] Blue => ImageMakerTests.Picture(color: Color.Blue);

    [Fact]
    public void Sends_nothing_before_make_and_then_what_is_in_the_box() => With("A  harbour\n\n\n\u200bat dawn", async (form, requests) =>
    {
        await Task.Delay(50);
        Assert.Empty(requests);
        Assert.Equal(("A harbour \\u200Bat dawn", ("Make", false)), (form.description.Text, Buttons(form)));
        Assert.Equal((0, 0, null as IButtonControl), (form.description.SelectionStart, form.description.SelectionLength, form.AcceptButton));
        Assert.Contains("some-model (Google)", form.status.Text);
        form.description.Text = " ";
        form.make.PerformClick();
        Assert.Empty(requests);
        form.description.Text = " A storm ";
        form.shape.SelectedIndex = (int)ImageShape.Square;
        form.make.PerformClick();
        Assert.Equal(("A storm", ImageShape.Square), (requests.Single().Description, requests[0].Shape));
        Assert.Equal(("Stop", false), Buttons(form));
        form.description.Text = "Typed while it was being made";
        requests[0].Answer.SetResult(Red);
        await Task.Delay(50);
        Assert.Equal(("Again", true), Buttons(form));
        form.insert.PerformClick();
        IsResult(form, Red, "A storm");
    });

    [Fact]
    public void Again_replaces_the_picture_and_an_error_does_not() => With("A harbour", async (form, requests) =>
    {
        form.make.PerformClick();
        requests[0].Answer.SetResult(Red);
        await Task.Delay(50);
        form.description.Text = "Another harbour";
        form.make.PerformClick();
        Assert.Equal(("Stop", false), Buttons(form)); // no Insert of the old one while the new one comes in
        requests[1].Answer.SetException(new Exception("Out of credit"));
        await Task.Delay(50);
        Assert.Equal(("Out of credit", ("Again", true)), (form.status.Text, Buttons(form)));
        form.make.PerformClick();
        requests[2].Answer.SetResult(Blue);
        await Task.Delay(50);
        form.insert.PerformClick();
        IsResult(form, Blue, "Another harbour");
    });

    [Fact]
    public void A_late_answer_after_stop_changes_nothing() => With("A harbour", async (form, requests) =>
    {
        form.make.PerformClick();
        form.make.PerformClick(); // Stop
        Assert.True(requests.Single().Cancellation.IsCancellationRequested);
        Assert.Equal(("Stopped.", ("Make", false)), (form.status.Text, Buttons(form)));
        form.make.PerformClick();
        requests[0].Answer.SetResult(Red);
        await Task.Delay(50);
        Assert.Equal(("Stop", false), Buttons(form)); // the second one is still on its way
        Assert.False(requests[1].Cancellation.IsCancellationRequested);
        requests[1].Answer.SetResult(Blue);
        await Task.Delay(50);
        form.insert.PerformClick();
        IsResult(form, Blue, "A harbour");
    });

    [Fact]
    public void Closing_stops_the_request()
    {
        List<Request> made = [];
        ImageForm? closed = null;
        With("A harbour", async (form, requests) =>
        {
            (made, closed) = (requests, form);
            form.make.PerformClick();
            form.Close();
            Assert.True(requests.Single().Cancellation.IsCancellationRequested);
            requests[0].Answer.SetResult(Red);
            await Task.Yield();
        });
        Assert.Null(closed!.Result);
    }

    [Fact]
    public void Closes_when_the_chat_is_stopped_from_outside()
    {
        DialogResult? answer = null;
        var thread = new Thread(() =>
        {
            using var stop = new CancellationTokenSource(300);
            using var form = new ImageForm("A harbour", ImageShape.Square, "m", (_, _, _) => throw new InvalidOperationException()) { Opacity = 0 };
            form.CloseWhen(stop.Token);
            answer = form.ShowDialog();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)));
        Assert.Equal(DialogResult.Cancel, answer);
    }

    [Fact]
    public void A_key_stays_with_its_provider()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                AiProfile[] chat = [new() { Provider = LLmProviders.Anthropic, Model = "c", ApiKey = "claude-key" }, new() { Provider = LLmProviders.OpenAi, Model = "g", ApiKey = "openai-key" }];
                using var fresh = new ImageSettingsForm(null, chat);
                Assert.True(fresh.key.Properties.UseSystemPasswordChar);
                Assert.Equal(("Google", "", "gemini-nano-banana-2.1"), (fresh.provider.Text, fresh.key.Text, fresh.model.Text));
                fresh.key.Text = "google-key";
                fresh.provider.SelectedIndex = 1;
                Assert.Equal(("openai-key", "gpt-image-2.6-flare"), (fresh.key.Text, fresh.model.Text));
                fresh.provider.SelectedIndex = 2;
                Assert.Equal("", fresh.key.Text);

                // one that Woord does not have, typed in the settings file
                using var odd = new ImageSettingsForm(new() { Provider = LLmProviders.Anthropic, Model = "c", ApiKey = "claude-key" }, []);
                Assert.Equal(("Google", "", "gemini-nano-banana-2.1"), (odd.provider.Text, odd.key.Text, odd.model.Text));

                using var form = new ImageSettingsForm(new() { Provider = LLmProviders.OpenAi, Model = "my-own", ApiKey = "other-key" }, chat) { Opacity = 0, ShowInTaskbar = false };
                Assert.Equal(("OpenAI", "other-key", "my-own"), (form.provider.Text, form.key.Text, form.model.Text));
                form.Show();
                form.model.Text = "";
                form.ok.PerformClick();
                Assert.Equal((DialogResult.None, "Choose a model."), (form.DialogResult, form.status.Text));
                form.model.Text = " my-own ";
                form.ok.PerformClick();
                Assert.Equal((DialogResult.OK, LLmProviders.OpenAi, "other-key", "my-own"), (form.DialogResult, form.Profile!.Provider, form.Profile.ApiKey, form.Profile.Model));

                using var none = new ImageSettingsForm(form.Profile, chat) { Opacity = 0, ShowInTaskbar = false };
                none.Show();
                none.key.Text = "";
                none.ok.PerformClick();
                Assert.Equal((DialogResult.OK, null), (none.DialogResult, none.Profile));
            }
            catch (Exception e) { failure = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) throw new Exception(failure.Message, failure);
    }
}
