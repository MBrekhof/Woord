using System.Data;
using System.Windows.Forms;
using DevExpress.XtraRichEdit;
using DevExpress.XtraRichEdit.Export;
using Microsoft.Extensions.AI;
using Woord.Ai;

namespace Woord.Tests;

public class DocumentToolsTests
{
    static DataTable Records()
    {
        var table = new DataTable();
        table.Columns.Add("Name");
        table.Columns.Add("Last name");
        return table;
    }

    /// <summary>Runs on a UI thread with a message loop, and calls the tools from a worker thread, as the chat does.</summary>
    internal static void With(string text, Func<RichEditControl, Func<string, object?, string>, Task> test, DataTable? records = null, Func<string, ImageShape, CancellationToken, MadeImage?>? image = null, Func<bool>? track = null, Databases? databases = null)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            using var form = new Form { ShowInTaskbar = false, Opacity = 0 };
            var editor = new RichEditControl { Dock = DockStyle.Fill };
            form.Controls.Add(editor);
            form.Shown += async (_, _) =>
            {
                try
                {
                    editor.Document.Text = text;
                    editor.ClearUndo();
                    var tools = new DocumentTools(editor, () => records ?? Records(), image, track, databases).Functions().ToDictionary(f => f.Name);
                    await test(editor, (name, arguments) =>
                    {
                        var call = Task.Run(async () => (await tools[name].InvokeAsync(new AIFunctionArguments(
                            arguments?.GetType().GetProperties().ToDictionary(p => p.Name, p => p.GetValue(arguments)))))?.ToString() ?? "");
                        while (!call.IsCompleted) Application.DoEvents();
                        return call.GetAwaiter().GetResult();
                    });
                }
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

    static string Lines(RichEditControl editor) => editor.Document.Text.ReplaceLineEndings("|").TrimEnd('|');

    static void UndoesInOneStep(RichEditControl editor, string before)
    {
        Assert.True(editor.CanUndo);
        editor.Undo();
        Assert.Equal(before, Lines(editor));
    }

    [Fact]
    public void Reads_in_parts() => With(string.Join("\r\n", Enumerable.Range(1, 300).Select(i => $"Paragraph {i} " + new string('x', 100))), async (editor, call) =>
    {
        var part = call("read_document", null);
        Assert.StartsWith("1: Paragraph 1 ", part);
        Assert.Contains("There is more: 300 paragraphs in all. Continue with first=", part);
        var next = int.Parse(part[(part.LastIndexOf('=') + 1)..^2]);
        Assert.StartsWith($"{next}: Paragraph {next} ", call("read_document", new { first = next }));
    });

    [Fact]
    public void Replaces_text_and_keeps_its_formatting() => With("One two three.\r\nNext.", async (editor, call) =>
    {
        var two = editor.Document.CreateRange(4, 3);
        var format = editor.Document.BeginUpdateCharacters(two);
        format.Bold = true;
        editor.Document.EndUpdateCharacters(format);
        editor.ClearUndo();

        Assert.Equal("Replaced.", call("replace_text", new { find = "two", replacement = "twenty" }));
        Assert.Equal("One twenty three.|Next.", Lines(editor));
        foreach (var (position, bold) in new[] { (3, false), (4, true), (9, true), (10, false) })
        {
            format = editor.Document.BeginUpdateCharacters(editor.Document.CreateRange(position, 1));
            Assert.Equal((position, bold), (position, format.Bold == true));
            editor.Document.EndUpdateCharacters(format);
        }
        UndoesInOneStep(editor, "One two three.|Next.");
    });

    [Theory]
    [InlineData("One.", "New one.", "New one.|Two.|Three.")]
    [InlineData("Two.", "", "One.||Three.")]
    [InlineData("One.\r\nTwo.", "Both.", "Both.|Three.")]
    [InlineData("One.\nTwo.\n", "Both.", "Both.|Three.")]
    [InlineData("Two.", "A.\n\nB.", "One.|A.|B.|Three.")]
    [InlineData("Two.", "A **bold** word", "One.|A bold word|Three.")]
    [InlineData("Two.", "# Head\n\nText", "One.|Head|Text|Three.")]
    [InlineData("Three.", "# Head\n\n- a\n- b", "One.|Two.|Head|a|b")]
    public void Replaces_whole_paragraphs(string find, string replacement, string expected) => With("One.\r\nTwo.\r\nThree.", async (editor, call) =>
    {
        Assert.Equal("Replaced.", call("replace_text", new { find, replacement }));
        Assert.Equal(expected, string.Join('|', editor.Document.Paragraphs.Select(p => editor.Document.GetText(p.Range, new PlainTextDocumentExporterOptions { ExportBulletsAndNumbering = false }).Trim())).TrimEnd('|'));
        UndoesInOneStep(editor, "One.|Two.|Three.");
    });

    [Fact]
    public void Text_as_read_can_be_found_again_in_a_list() => With("x", async (editor, call) =>
    {
        call("replace_text", new { find = "x", replacement = "# Head\n\n- first\n- second" });
        Assert.Equal("1: # Head|2: - first|3: - second", call("read_document", null).ReplaceLineEndings("|").TrimEnd('|'));
        Assert.Equal("Replaced.", call("replace_text", new { find = "first", replacement = "changed" }));
        Assert.Contains("2: - changed", call("read_document", null));
    });

    [Theory]
    [InlineData("One two three.", "two", "# Head", "1: One|2: # Head|3: three.")] // the rest of a sentence does not become a heading
    [InlineData("Title\r\nText", "Title", "# New title", "1: # New title|2: Text")]
    [InlineData("Title\r\nText", "Text", "- a\n- b", "1: Title|2: - a|3: - b")]
    [InlineData("Title\r\nText\r\nEnd", "Text", "| a | b |\n|---|---|\n| c | d |", "1: Title|2: a|3: b|4: c|5: d|7: End")]
    public void Formatted_paragraphs_keep_to_themselves(string text, string find, string replacement, string expected) => With(text, async (editor, call) =>
    {
        Assert.Equal("Replaced.", call("replace_text", new { find, replacement }));
        Assert.Equal(expected, call("read_document", null).ReplaceLineEndings("|").TrimEnd('|'));
        UndoesInOneStep(editor, text.ReplaceLineEndings("|"));
    });

    [Fact]
    public void Text_after_a_heading_is_no_heading() => With("x\r\nEnd", async (editor, call) =>
    {
        call("replace_text", new { find = "x", replacement = "# Head" });
        call("insert_text", new { text = "Normal {{Name}}.\n\nMore.", after = "Head" });
        Assert.Matches(@"^1: # Head\|2: Normal .*\.\|3: More\.\|4: End$", call("read_document", null).ReplaceLineEndings("|").TrimEnd('|'));
        float? Size(int paragraph)
        {
            var format = editor.Document.BeginUpdateCharacters(editor.Document.CreateRange(editor.Document.Paragraphs[paragraph].Range.Start, 3));
            try { return format.FontSize; }
            finally { editor.Document.EndUpdateCharacters(format); }
        }
        Assert.Equal(Size(3), Size(1));
        Assert.Equal(Size(3), Size(2));
        Assert.True(Size(0) > Size(1));
    });

    [Fact]
    public void Refuses_what_is_not_exact() => With("same same other", async (editor, call) =>
    {
        Assert.StartsWith("Error: that text occurs 2 times", call("replace_text", new { find = "same", replacement = "x" }));
        Assert.StartsWith("Error: that text is not in", call("replace_text", new { find = "Other", replacement = "x" }));
        Assert.Equal("same same other", Lines(editor));
        Assert.Equal("Replaced 2 times.", call("replace_text", new { find = "same", replacement = "x", all = true }));
        Assert.Equal("x x other", Lines(editor));
        UndoesInOneStep(editor, "same same other");
    });

    [Fact]
    public void Replaces_the_selection() => With("One.\r\nTwo.\r\nThree.", async (editor, call) =>
    {
        Assert.StartsWith("Error: nothing is selected", call("replace_selection", new { text = "x" }));
        editor.Document.Selection = editor.Document.Paragraphs[1].Range;
        Assert.Equal("Two.", call("read_selection", null));
        call("replace_selection", new { text = "Changed." });
        Assert.Equal("One.|Changed.|Three.", Lines(editor));
        UndoesInOneStep(editor, "One.|Two.|Three.");
    });

    [Fact]
    public void Inserts_after_a_paragraph_at_the_end_and_at_the_cursor() => With("One.\r\nTwo.", async (editor, call) =>
    {
        call("insert_text", new { text = "Between.", after = "One" });
        Assert.Equal("One.|Between.|Two.", Lines(editor));
        UndoesInOneStep(editor, "One.|Two.");
        call("insert_text", new { text = "## Last\n\nwords", at_end = true });
        Assert.Equal("One.|Two.|Last|words", Lines(editor));
        UndoesInOneStep(editor, "One.|Two.");
        editor.Document.CaretPosition = editor.Document.CreatePosition(3);
        call("insert_text", new { text = " more" });
        Assert.Equal("One more.|Two.", Lines(editor));
        Assert.StartsWith("Error: the text to insert after is not", call("insert_text", new { text = "x", after = "Four" }));
    });

    [Fact]
    public void Makes_merge_fields() => With("", async (editor, call) =>
    {
        Assert.Equal("Name\nLast name", call("list_merge_fields", null));
        call("insert_text", new { text = "Dear {{Name}} {{Last name}},\n\nThis is **for you**, {{Name}}. {{Unknown}}" });
        var document = editor.Document;
        Assert.Equal(["MERGEFIELD Name", "MERGEFIELD \"Last name\"", "MERGEFIELD Name"], document.Fields.Select(f => document.GetText(f.CodeRange).Trim()));
        Assert.Contains("{{Unknown}}", document.Text);
    });

    [Fact]
    public void A_protected_document_is_only_read() => With("First\r\nLast", async (editor, call) =>
    {
        editor.Document.Selection = editor.Document.Paragraphs[0].Range;
        editor.Document.Protect("secret");
        foreach (var tool in new[] { "replace_selection", "insert_text", "insert_chart", "insert_data_chart", "change_chart" })
            Assert.StartsWith("Error: the document is protected", call(tool, null));
        Assert.StartsWith("Error: the document is protected", call("replace_text", new { find = "First", replacement = "x" }));
        Assert.Equal("First|Last", Lines(editor));
        Assert.StartsWith("1: First", call("read_document", null));
        Assert.Equal("First", call("read_selection", null));
        editor.Document.Unprotect();
        Assert.Equal("Replaced.", call("replace_text", new { find = "First", replacement = "x" }));
        editor.Document.Protect("secret", DevExpress.XtraRichEdit.API.Native.DocumentProtectionType.None);
        Assert.True(editor.Document.IsDocumentProtected);
        Assert.Equal("Replaced.", call("replace_text", new { find = "Last", replacement = "y" }));
    });

    [Fact]
    public void A_merge_field_has_the_format_it_was_written_in() => With("", async (editor, call) =>
    {
        call("insert_text", new { text = "At **{{Name}}** and **our {{Last name}} shop**, *{{Name}}*, {{Name}} **now**.\n\n# For {{Name}}" });
        var document = editor.Document;
        string Format(DevExpress.XtraRichEdit.API.Native.DocumentRange range)
        {
            var format = document.BeginUpdateCharacters(range);
            try { return $"{(format.Bold == true ? "b" : "")}{(format.Italic == true ? "i" : "")}{format.FontSize}"; }
            finally { document.EndUpdateCharacters(format); }
        }
        var (normal, head) = (Format(document.CreateRange(0, 2)), Format(document.CreateRange(document.Paragraphs[1].Range.Start, 3)));
        Assert.NotEqual(normal, head);
        string[] expected = ["b" + normal, "b" + normal, "i" + normal, normal, head];
        Assert.Equal(expected, document.Fields.Select(f => Format(f.ResultRange)));
        Assert.Equal(expected, document.Fields.Select(f => Format(f.CodeRange)));
        // And with a record in it
        editor.Options.MailMerge.DataSource = new[] { new { Name = "Anna" } };
        editor.Options.MailMerge.ViewMergedData = true;
        document.Fields.Update();
        Assert.Equal("Anna", document.GetText(document.Fields[0].ResultRange));
        Assert.Equal("b" + normal, Format(document.Fields[0].ResultRange));
        Assert.Equal(normal, Format(document.Fields[3].ResultRange));
    });

    [Fact]
    public void Never_fetches_pictures_or_passes_html() => With("x", async (editor, call) =>
    {
        call("insert_text", new { text = "**a** ![chart](http://127.0.0.1:9/leak?secret) <img src=\"http://127.0.0.1:9/leak\"> end" });
        Assert.Empty(editor.Document.Images);
        Assert.Contains("[chart]", editor.Document.Text);
        Assert.Contains("<img src=", editor.Document.Text);
    });

    [Theory]
    [InlineData("One\r\n\r\nTwo\r\n\r\nThree", "\n\n", "\n", "One|Two|Three")]
    [InlineData("One. Two.", "One. ", "One.\n", "One.|Two.")]
    [InlineData("One, two", ", ", "\n", "One|two")]
    [InlineData("One two three.", " two", " 2 **b**", "One 2 b three.")]
    [InlineData("One two three.", "two ", "**2** ", "One 2 three.")]
    [InlineData("Heading", "Heading", "1\\. Overview, 5 \\* 3", "1. Overview, 5 * 3")]
    [InlineData("One two.", "two", "\n\n", "One |.")]
    [InlineData("One two.", "two", "#", "One .")]
    public void Edges_of_the_new_text(string text, string find, string replacement, string expected) => With(text, async (editor, call) =>
    {
        Assert.StartsWith("Replaced", call("replace_text", new { find, replacement, all = true }));
        Assert.Equal(expected, Lines(editor));
        UndoesInOneStep(editor, text.ReplaceLineEndings("|"));
    });

    [Theory]
    [InlineData("\n\nNew para", 4, "One.|New para|Next")]
    [InlineData("New para\n", 5, "One.|New para|Next")]
    [InlineData(" a **b**", 4, "One. a b|Next")]
    [InlineData("\n\n", 2, "On|e.|Next")]
    [InlineData("\n# Head\n", 2, "On|Head|e.|Next")]
    public void Edges_of_text_at_the_cursor(string text, int caret, string expected) => With("One.\r\nNext", async (editor, call) =>
    {
        editor.Document.CaretPosition = editor.Document.CreatePosition(caret);
        call("insert_text", new { text });
        Assert.Equal(expected, Lines(editor));
    });

    [Fact]
    public void A_typed_number_does_not_become_a_list() => With("x\r\nEnd", async (editor, call) =>
    {
        call("replace_text", new { find = "x", replacement = "# 2\\. Next" });
        call("replace_text", new { find = "2. Next", replacement = "2. Overview" });
        Assert.Equal("1: # 2. Overview|2: End", call("read_document", null).ReplaceLineEndings("|").TrimEnd('|'));
    });

    [Fact]
    public void An_edit_leaves_other_fields_alone() => With("alpha beta gamma. Start ", async (editor, call) =>
    {
        var document = editor.Document;
        var field = document.Fields.Create(document.CreatePosition(0), "DATE \\@ \"d MMMM yyyy\""); // not updated yet, so it changes length when it is
        call("replace_text", new { find = "beta", replacement = "BETA" });
        Assert.Contains("alpha BETA gamma. Start", document.Text);
        Assert.Equal(0, field.ResultRange.Length);
    });

    [Fact]
    public void Blocks_in_place_of_a_link_go_where_the_link_was() => With("Go here now. Or rather later.", async (editor, call) =>
    {
        var link = editor.Document.Hyperlinks.Create(editor.Document.CreateRange(3, 4));
        link.NavigateUri = "https://example.com/a/long/address";
        call("replace_text", new { find = "here", replacement = "# Head" });
        Assert.Equal("Go |Head| now. Or rather later.", Lines(editor));
    });

    [Theory]
    [InlineData("\n", "Go | now. Or rather later, that is plenty of text after the link.")]
    [InlineData("# Head\n", "Go |Head| now. Or rather later, that is plenty of text after the link.")]
    public void A_line_end_in_place_of_a_link(string replacement, string expected) => With("Go here now. Or rather later, that is plenty of text after the link.", async (editor, call) =>
    {
        editor.Document.Hyperlinks.Create(editor.Document.CreateRange(3, 4)).NavigateUri = "https://example.com/a/long/address";
        call("replace_text", new { find = "here", replacement });
        Assert.Equal(expected, Lines(editor));
    });

    [Fact]
    public void A_heading_in_place_of_a_link_at_the_end() => With("Go here", async (editor, call) =>
    {
        editor.Document.Hyperlinks.Create(editor.Document.CreateRange(3, 4)).NavigateUri = "https://example.com/a/long/address";
        call("replace_text", new { find = "here", replacement = "# Head\n" });
        Assert.Equal("Go |Head", Lines(editor));
    });

    [Theory]
    [InlineData("Hello\r\nworld", "\n", " ", "Hello world")]
    [InlineData("One\r\nTwo", "\n", "\n\n", "One||Two")]
    [InlineData("One\r\n\r\n\r\nTwo", "\n\n\n", "\n\n", "One||Two")]
    public void Line_ends_as_the_text_to_find(string text, string find, string replacement, string expected) => With(text, async (editor, call) =>
    {
        Assert.Equal("Replaced.", call("replace_text", new { find, replacement }));
        Assert.Equal(expected, Lines(editor));
        UndoesInOneStep(editor, text.ReplaceLineEndings("|"));
    });

    [Theory]
    [InlineData("First one.\r\nSecond.", "First one.\n", "", "Second.", false)]
    [InlineData("First one.\vSecond.", "First one.\n", "First one. ", "First one. Second.", false)]
    [InlineData("First one.\r\nSecond.", "First one.\n", "First. ", "First. |Second.", true)]
    public void Says_that_the_end_of_the_paragraph_stayed_only_when_it_did(string text, string find, string replacement, string expected, bool stayed) => With(text, async (editor, call) =>
    {
        var answer = call("replace_text", new { find, replacement });
        Assert.Equal(expected, Lines(editor));
        Assert.Equal(stayed, answer.Contains("stayed"));
    });

    [Fact]
    public void Text_that_was_deleted_with_tracked_changes_is_not_found() => With("One two three.", async (editor, call) =>
    {
        editor.Document.TrackChanges.Enabled = true;
        editor.Document.Delete(editor.Document.CreateRange(4, 4));
        Assert.Equal("1: One three.", call("read_document", null).Trim());
        Assert.StartsWith("Error", call("replace_text", new { find = "two", replacement = "2" }));
        Assert.Equal("Replaced.", call("replace_text", new { find = "One three", replacement = "All" }));
        editor.Document.Revisions.AcceptAll();
        Assert.Equal("All.", Lines(editor));
    });

    [Fact]
    public void Several_selections() => With("One two three.", async (editor, call) =>
    {
        editor.Document.Selections.Add(editor.Document.CreateRange(0, 3));
        editor.Document.Selections.Add(editor.Document.CreateRange(8, 5));
        Assert.Equal("One\nthree", call("read_selection", null));
        Assert.StartsWith("Error: several", call("replace_selection", new { text = "x" }));
        Assert.Equal("One two three.", Lines(editor));
    });

    [Fact]
    public void Tracked_changes_read_as_if_accepted() => With("One two three.\r\nGone\r\nEnd", async (editor, call) =>
    {
        editor.Document.TrackChanges.Enabled = true;
        call("replace_text", new { find = "two", replacement = "zwei" });
        editor.Document.Delete(editor.Document.Paragraphs[1].Range);
        Assert.Equal("1: One zwei three.|3: End", call("read_document", null).ReplaceLineEndings("|").TrimEnd('|'));
        editor.Document.Revisions.AcceptAll();
        Assert.Equal("One zwei three.|End", Lines(editor));
    });

    [Fact]
    public void Finds_a_line_end_within_a_paragraph() => With("One\vtwo", async (editor, call) =>
    {
        var read = call("read_document", null).ReplaceLineEndings("\n").Trim()[3..];
        Assert.Equal("Replaced.", call("replace_text", new { find = read, replacement = "Three" }));
        Assert.Equal("Three", Lines(editor));
    });

    [Fact]
    public void Every_parameter_has_one_type() => With("", async (editor, call) =>
        Assert.DoesNotContain("null", string.Concat(new DocumentTools(editor, Records, (_, _, _) => null).Functions().Select(f => f.JsonSchema.GetProperty("properties").ToString().Replace("\"default\": null", "")))));

    [Fact]
    public void Leaves_a_read_only_document_alone() => With("One.", async (editor, call) =>
    {
        editor.ReadOnly = true;
        Assert.ThrowsAny<Exception>(() => { call("replace_text", new { find = "One", replacement = "Two" }); });
        Assert.Equal("One.", Lines(editor));
    });
}
