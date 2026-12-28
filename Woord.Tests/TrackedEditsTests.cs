using System.Drawing;
using System.Drawing.Imaging;
using DevExpress.Office.Services;
using DevExpress.XtraRichEdit;
using DevExpress.XtraSpreadsheet.Services;
using DevExpress.XtraRichEdit.API.Native;
using DevExpress.XtraRichEdit.Export;
using Woord.Ai;
using Xunit;

namespace Woord.Tests;

/// <summary>The switch that makes the edits of the chat tracked changes.</summary>
public class TrackedEditsTests
{
    static TrackedEditsTests() => OfficeCharts.Instance.ActivateWinFormsCharts();

    const string Blocks = "# Head\n\n- a\n- b", Grid = "| A | B |\n|---|---|\n| 1 | 2 |";

    static MadeImage Picture()
    {
        using var bitmap = new Bitmap(20, 20);
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return new(stream.ToArray(), "x");
    }

    /// <summary>Every paragraph with its style, list and place, and what else there is.</summary>
    static string Show(RichEditControl editor)
    {
        var document = editor.Document;
        var text = new PlainTextDocumentExporterOptions { ExportBulletsAndNumbering = false };
        return string.Join("|", document.Paragraphs.Select(p => $"{(p.Style.Name == "Normal" ? "" : p.Style.Name + ":")}{(p.OutlineLevel > 0 ? "#" : "")}{(p.IsInList ? "-" : "")}{(p.Alignment == ParagraphAlignment.Center ? "=" : "")}{(document.Tables.GetTableCell(p.Range.Start) == null ? "" : "[]")}{document.GetText(p.Range, text).Trim('\r', '\n')}"))
            + $" tables {document.Tables.Count} shapes {document.Shapes.Count}";
    }

    static ParagraphStyle Heading(Document document)
    {
        var style = document.ParagraphStyles.CreateNew();
        (style.Name, style.OutlineLevel) = ("Title 1", 1);
        document.ParagraphStyles.Add(style);
        return style;
    }

    /// <summary>One, Two, Three (a heading), a table with Cell and Other, and Last.</summary>
    static void Fill(RichEditControl editor)
    {
        var document = editor.Document;
        document.Text = "One two three.\r\nSecond line.\r\nHeading.\r\nBefore the table.\r\nLast one.";
        document.Paragraphs[2].Style = Heading(document);
        document.Paragraphs[1].Alignment = ParagraphAlignment.Center;
        var table = document.Tables.Create(document.Paragraphs[4].Range.Start, 1, 2);
        document.InsertText(table[0, 0].Range.Start, "Cell");
        document.InsertText(table[0, 1].Range.Start, "Other");
        Markdown.Insert(document, document.Range.End, "Before the list.\n\n- In a list.\n- Next item.", normal: true);
        editor.ClearUndo();
    }

    /// <summary>Does the same edit without tracking, and with it followed by Accept, Reject or Undo.</summary>
    static void Check(string tool, object arguments, (string With, string Without)? known = null)
    {
        string plain = "", accepted = "";
        DocumentToolsTests.With("", async (editor, call) =>
        {
            Fill(editor);
            Assert.DoesNotContain("Error", call(tool, arguments));
            Assert.Empty(editor.Document.Revisions);
            plain = Show(editor);
        }, image: (_, _, _) => Picture());
        DocumentToolsTests.With("", async (editor, call) =>
        {
            Fill(editor);
            var before = Show(editor);
            editor.Options.Annotations.Author = "Me";
            foreach (var way in new[] { "undo", "reject", "accept" })
            {
                Assert.DoesNotContain("Error", call(tool, arguments));
                Assert.NotEmpty(editor.Document.Revisions);
                Assert.All(editor.Document.Revisions, r => Assert.Equal(DocumentTools.Author, r.Author));
                Assert.Equal((false, "Me"), (editor.Document.TrackChanges.Enabled, editor.Options.Annotations.Author));
                if (way == "undo") editor.Undo();
                else if (way == "reject") editor.Document.Revisions.RejectAll();
                else editor.Document.Revisions.AcceptAll();
                Assert.Empty(editor.Document.Revisions);
                if (way == "accept") accepted = Show(editor);
                else Assert.Equal((way, before), (way, Show(editor)));
            }
        }, image: (_, _, _) => Picture(), track: () => true);
        // Where an empty line is left, or the rest of a heading stays one, it is known, and nothing else differs.
        Assert.Equal(plain, known is { } part ? accepted.Replace(part.With, part.Without) : accepted);
        if (known != null) Assert.NotEqual(plain, accepted);
    }

    static object Replace(string find, string replacement) => new { find, replacement };

    [Fact] public void Words() => Check("replace_text", Replace("two", "2"));
    [Fact] public void Words_in_bold() => Check("replace_text", Replace("two", "**two**"));
    [Fact] public void A_line() => Check("replace_text", Replace("Second line.", "Something else."));
    [Fact] public void A_line_with_a_line_end() => Check("replace_text", Replace("Second line.", "World\n"));
    [Fact] public void The_end_of_a_line_by_a_line_end() => Check("replace_text", Replace(" line.", "\n"));
    [Fact] public void Text_that_goes() => Check("replace_text", Replace("Second line.", ""));
    [Fact] public void Paragraphs_that_are_joined() => Check("replace_text", Replace("three.\nSecond", "three. Second"));
    [Fact] public void A_line_that_becomes_blocks() => Check("replace_text", Replace("One two three.", Blocks));
    [Fact] public void A_line_before_a_heading_that_becomes_blocks() => Check("replace_text", Replace("Second line.", Blocks));
    [Fact] public void The_words_of_a_list_item() => Check("replace_text", Replace("In a list.", "Something else."));
    [Fact] public void A_list_item_that_becomes_blocks() => Check("replace_text", Replace("In a list.", "# Head\n\nText."));
    [Fact] public void A_line_before_a_list_that_becomes_blocks() => Check("replace_text", Replace("Before the list.", "# Head\n\nText."));
    [Fact] public void The_last_list_item_that_becomes_blocks() => Check("replace_text", Replace("Next item.", "# Head\n\nText."), known: ("Text.|- ", "Text. "));
    [Fact] public void New_text_after_a_list_item() => Check("insert_text", new { text = "Text.", after = "In a list." });
    [Fact] public void New_blocks_after_a_list_item() => Check("insert_text", new { text = "# Head\n\nText.", after = "In a list." });
    [Fact] public void A_picture_after_a_list_item() => Check("insert_image", new { description = "x", shape = "square", after = "In a list." });
    [Fact] public void A_picture_after_a_heading() => Check("insert_image", new { description = "x", shape = "square", after = "Heading." });
    [Fact] public void New_text_after_a_heading() => Check("insert_text", new { text = "Text.", after = "Heading." });
    [Fact] public void A_heading_that_becomes_blocks() => Check("replace_text", Replace("Heading.", Blocks));
    [Fact] public void A_line_that_becomes_a_table() => Check("replace_text", Replace("Second line.", Grid));
    [Fact] public void A_line_before_a_table_that_becomes_blocks() => Check("replace_text", Replace("Before the table.", Blocks), known: ("-b||", "-b|"));
    [Fact] public void The_only_line_of_a_cell_that_becomes_blocks() => Check("replace_text", Replace("Cell", Blocks), known: ("-[]b|[]|", "-[]b|"));
    [Fact] public void A_line_after_a_table_that_becomes_blocks() => Check("replace_text", Replace("Last one.", Blocks));
    [Fact] public void New_text() => Check("insert_text", new { text = "New one.\n\nAnd **another**.", after = "Second line." });
    [Fact] public void New_blocks() => Check("insert_text", new { text = Blocks, after = "Second line." });
    [Fact] public void New_blocks_at_the_end() => Check("insert_text", new { text = Blocks, at_end = true });
    [Fact] public void A_new_table() => Check("insert_text", new { text = Grid, after = "Second line." });
    [Fact] public void A_merge_field() => Check("insert_text", new { text = "Dear {{Name}},", after = "Second line." });
    [Fact] public void A_picture() => Check("insert_image", new { description = "x", shape = "square", after = "Second line." });
    [Fact] public void A_chart() => Check("insert_chart", new { type = "column", title = "T", data = "| x | A |\n|---|---|\n| a | 1 |\n| b | 2 |", after = "Second line." });

    // More than one paragraph, or only a part of one.
    [Fact] public void A_line_and_a_heading_that_are_joined() => Check("replace_text", Replace("line.\nHeading.", "line. Heading."));
    [Fact] public void A_line_before_a_heading_that_goes() => Check("replace_text", Replace("Second line.\n", ""));
    [Fact] public void Two_lines_that_become_blocks() => Check("replace_text", Replace("One two three.\nSecond line.", Blocks));
    [Fact] public void A_line_and_a_heading_that_become_blocks() => Check("replace_text", Replace("Second line.\nHeading.", Blocks));
    [Fact] public void The_end_of_a_line_and_the_next_that_become_blocks() => Check("replace_text", Replace("three.\nSecond line.", Blocks));
    [Fact] public void The_end_of_a_line_and_the_start_of_a_heading_that_become_blocks() => Check("replace_text", Replace("line.\nHead", Blocks), known: ("Title 1:#ing", "=ing"));
    [Fact] public void The_start_of_a_line_that_becomes_blocks() => Check("replace_text", Replace("One", Blocks));
    [Fact] public void The_end_of_a_line_that_becomes_blocks() => Check("replace_text", Replace("three.", Blocks));
    [Fact] public void The_start_of_a_heading_that_becomes_blocks() => Check("replace_text", Replace("Head", Blocks), known: ("Title 1:#ing", "ing"));
    [Fact] public void The_middle_of_a_heading_that_becomes_blocks() => Check("replace_text", Replace("ad", Blocks));
    [Fact] public void The_end_of_a_heading_that_becomes_blocks() => Check("replace_text", Replace("ding.", Blocks));
    [Fact] public void The_end_of_a_list_item_that_becomes_blocks() => Check("replace_text", Replace("a list.", "# Head\n\nText."));
    [Fact] public void Two_list_items_that_are_joined() => Check("replace_text", Replace("list.\nNext", "list. Next"));
    [Fact] public void Every_occurrence_that_becomes_blocks() => Check("replace_text", new { find = "e", replacement = "# Head", all = true }, known: ("#Head||#Head", "#Head|#Head"));

    [Fact]
    public void Two_occurrences_next_to_each_other_both_become_blocks()
    {
        foreach (var tracked in new[] { false, true })
            DocumentToolsTests.With("foofoo\r\nNext", async (editor, call) =>
            {
                call("replace_text", new { find = "foo", replacement = "# Head", all = true });
                editor.Document.Revisions.AcceptAll();
                Assert.Equal(tracked ? "Head||Head|Next" : "Head|Head|Next", Lines(editor)); // the empty line is known: its mark came with the second one
            }, track: () => tracked);
    }

    [Theory]
    [InlineData("insert_image")]
    [InlineData("insert_text")]
    public void What_comes_after_a_removed_heading_leaves_it_a_heading(string tool) => DocumentToolsTests.With("First\r\nHeading", async (editor, call) =>
    {
        editor.Document.Paragraphs[1].Style = Heading(editor.Document);
        var before = Show(editor);
        call("replace_text", Replace("Heading", ""));
        call(tool, tool == "insert_text" ? (object)new { text = "New", at_end = true } : new { description = "x", shape = "square", at_end = true });
        Assert.Equal(0, editor.Document.Paragraphs[^1].OutlineLevel);
        editor.Document.Revisions.RejectAll();
        Assert.Equal(before, Show(editor));
    }, image: (_, _, _) => Picture(), track: () => true);

    [Fact]
    public void At_the_cursor_and_in_a_header() => DocumentToolsTests.With("Old Live\r\nNext", async (editor, call) =>
    {
        var document = editor.Document;
        call("replace_text", Replace("Old ", ""));
        document.CaretPosition = document.CreatePosition(4);
        call("insert_text", new { text = Blocks });
        // Nothing that can fail while the header is open: the test would hang.
        T Header<T>(Func<SubDocument, T> read)
        {
            var header = document.Sections[0].BeginUpdateHeader();
            try { return read(header); }
            finally { document.Sections[0].EndUpdateHeader(header); }
        }
        Header(h => h.InsertText(h.Range.Start, "Top\r\nBottom"));
        Header(h =>
        {
            document.ChangeActiveDocument(h);
            return document.Selection = h.Paragraphs[0].Range;
        });
        Assert.Equal("Replaced.", call("replace_selection", new { text = "# Up" }));
        Assert.Equal([DocumentTools.Author], Header(h => document.Revisions.Get(h).Select(r => r.Author).Distinct().ToList()));
        document.Revisions.AcceptAll();
        Assert.Equal("Head|\u00B7a|\u00B7b|Live|Next", Lines(editor));
        Assert.Equal("Up|Bottom", Header(h => h.GetText(h.Range)).ReplaceLineEndings("|").TrimEnd('|'));
    }, track: () => true);

    // A table is tracked in another way than text.
    [Fact] public void A_line_before_a_list_that_becomes_a_table() => Check("replace_text", Replace("Before the list.", Grid), known: ("[]2|-", "[]2||-"));
    [Fact] public void A_line_and_a_heading_that_become_a_table() => Check("replace_text", Replace("Second line.\nHeading.", Grid), known: ("[]2|=|", "[]2||")); // an empty line in the middle

    /// <summary>Does edits after each other. Then what is new has to look right, and Reject has to give the document from before.</summary>
    static void After(string text, Action<Document>? prepare, (string Tool, object Arguments)[] steps, string accepted, bool tracked = true, string? rejected = null)
    {
        foreach (var way in new[] { "accept", "reject" })
            DocumentToolsTests.With(text, async (editor, call) =>
            {
                prepare?.Invoke(editor.Document);
                var before = Show(editor);
                foreach (var (tool, arguments) in steps) Assert.DoesNotContain("Error", call(tool, arguments));
                if (way == "accept") editor.Document.Revisions.AcceptAll();
                else editor.Document.Revisions.RejectAll();
                if (way == "accept" || tracked) Assert.Equal((way, way == "accept" ? accepted : rejected ?? before), (way, Show(editor)));
            }, track: () => tracked);
    }

    static void Link(Document document, int start, int length) => document.Hyperlinks.Create(document.CreateRange(start, length)).NavigateUri = "https://example.com";

    [Fact]
    public void New_text_that_is_replaced_keeps_its_own_format()
    {
        After("", null, [("insert_text", new { text = "# Title", at_end = true }), ("replace_text", Replace("Title", "- item"))], "-item tables 0 shapes 0", rejected: "- tables 0 shapes 0");
        After("First", null, [("insert_text", new { text = Grid, after = "First" }), ("replace_text", Replace("A", "# Head"))], "First|#[]Head|=[]B|[]1|[]2| tables 1 shapes 0");
    }

    [Fact]
    public void A_blank_line_after_a_heading_stays_a_normal_one() =>
        After("Heading\r\n\r\nNext", d => d.Paragraphs[0].Style = Heading(d), [("replace_text", Replace("Heading", "- a\n- b"))], "-a|-b||Next tables 0 shapes 0");

    [Fact]
    public void Blocks_for_a_link()
    {
        foreach (var tracked in new[] { false, true })
        {
            After("Link\r\nNext", d => Link(d, 0, 4), [("replace_text", Replace("Link", "# Head"))], "#Head|Next tables 0 shapes 0", tracked);
            After("First\r\nLink text\r\nNext", d => Link(d, 7, 4), [("replace_text", Replace("Link", "# Head"))], "First|#Head| text|Next tables 0 shapes 0", tracked);
            After("See Link\r\nNext", d => Link(d, 4, 4), [("replace_text", Replace("Link", "# Head"))], "See |#Head|Next tables 0 shapes 0", tracked);
            After("See Link\r\nNext", d => Link(d, 4, 4), [("replace_text", Replace("Link", "Site"))], "See Site|Next tables 0 shapes 0", tracked);
        }
    }

    [Fact]
    public void Blocks_for_a_table_and_the_text_after_it() => After("Before\r\nAfter\r\nNext", d =>
    {
        var table = d.Tables.Create(d.Paragraphs[1].Range.Start, 1, 2);
        d.InsertText(table[0, 0].Range.Start, "Cell");
        d.InsertText(table[0, 1].Range.Start, "Other");
    }, [("replace_text", Replace("Cell\nOther\nAfter", "# Head"))], "Before|#Head|Next tables 0 shapes 0");

    [Fact]
    public void What_the_user_inserted_with_tracking_keeps_its_format() => DocumentToolsTests.With("Before\r\nAfter", async (editor, call) =>
    {
        var document = editor.Document;
        var style = Heading(document);
        (document.TrackChanges.Enabled, editor.Options.Annotations.Author) = (true, "Me");
        document.InsertText(document.Paragraphs[1].Range.Start, "Mine\r\n");
        document.Paragraphs[1].Style = style;
        document.TrackChanges.Enabled = false;
        call("replace_text", Replace("Before", "# Head"));
        Assert.Equal(1, document.Paragraphs.Get(document.FindAll("Mine", SearchOptions.None)[0])[0].OutlineLevel);
        document.Revisions.AcceptAll();
        Assert.Equal("#Head|Title 1:#Mine|After tables 0 shapes 0", Show(editor));
    }, track: () => true);

    [Fact]
    public void Without_tracking_removed_text_that_is_there_takes_nothing_of_the_next_heading() => DocumentToolsTests.With("Old Live\r\nHeading", async (editor, call) =>
    {
        var document = editor.Document;
        document.Paragraphs[1].Style = Heading(document);
        document.TrackChanges.Enabled = true;
        document.Delete(document.CreateRange(0, 4));
        document.TrackChanges.Enabled = false;
        call("replace_text", Replace("Live", "# Head"));
        document.Revisions.AcceptAll();
        Assert.Equal("#Head||Title 1:#Heading tables 0 shapes 0", Show(editor));
    }, track: () => false);

    [Fact]
    public void A_picture_after_a_removed_line_leaves_its_line_spacing() => DocumentToolsTests.With("First\r\nOld", async (editor, call) =>
    {
        editor.Document.Paragraphs[1].LineSpacingType = ParagraphLineSpacing.Double;
        call("replace_text", Replace("Old", ""));
        call("insert_image", new { description = "x", shape = "square", at_end = true });
        editor.Document.Revisions.RejectAll();
        Assert.Equal(ParagraphLineSpacing.Double, editor.Document.Paragraphs[1].LineSpacingType);
    }, image: (_, _, _) => Picture(), track: () => true);

    [Fact]
    public void A_replaced_word_is_one_removal_and_one_insertion_in_the_formatting_of_the_old() => DocumentToolsTests.With("One two three.", async (editor, call) =>
    {
        var document = editor.Document;
        var old = document.BeginUpdateCharacters(document.CreateRange(4, 3));
        old.Italic = true;
        document.EndUpdateCharacters(old);
        foreach (var replacement in new[] { "second", "**second**" })
        {
            call("replace_text", Replace("two", replacement));
            Assert.Equal("Deleted Inserted", string.Join(" ", document.Revisions.Select(r => r.Type).Order(Comparer<RevisionType>.Create((a, b) => string.CompareOrdinal(a.ToString(), b.ToString())))));
            var added = document.BeginUpdateCharacters(document.Revisions.Single(r => r.Type == RevisionType.Inserted).Range);
            var (italic, bold) = (added.Italic, added.Bold);
            document.EndUpdateCharacters(added);
            Assert.Equal(replacement == "second" ? (true, false) : (false, true), (italic, bold)); // Markdown brings its own
            document.Revisions.RejectAll();
            Assert.Equal("One two three.", Lines(editor));
        }
    }, track: () => true);

    static string Lines(RichEditControl editor) => editor.Document.Text.ReplaceLineEndings("|").TrimEnd('|');

    /// <summary>What the chat reads after each step, and the text when all of it is accepted.</summary>
    static void Steps(string text, (string Tool, object Arguments)[] steps, string expected, DisplayForReviewMode mode = DisplayForReviewMode.SimpleMarkup) => DocumentToolsTests.With(text, async (editor, call) =>
    {
        editor.Options.Annotations.TrackChanges.DisplayForReviewMode = mode;
        foreach (var (tool, arguments) in steps) Assert.DoesNotContain("Error", call(tool, arguments));
        Assert.Equal(mode, editor.Options.Annotations.TrackChanges.DisplayForReviewMode);
        editor.Document.Revisions.AcceptAll();
        Assert.Equal(expected, Lines(editor));
    }, track: () => true);

    [Theory]
    [InlineData(DisplayForReviewMode.SimpleMarkup)]
    [InlineData(DisplayForReviewMode.AllMarkup)]
    [InlineData(DisplayForReviewMode.NoMarkup)]
    [InlineData(DisplayForReviewMode.Original)]
    public void Removed_text_is_not_found_again(DisplayForReviewMode mode)
    {
        Steps("foo and foe", [("replace_text", Replace("foo", "bar")), ("replace_text", Replace("foe", "foo")), ("replace_text", Replace("foo", "baz"))], "bar and baz", mode);
        Steps("One two three.", [("replace_text", Replace("two", "2")), ("replace_text", Replace("One 2 three.", "All new."))], "All new.", mode);
        Steps("One two three.", [("replace_text", Replace("two ", "")), ("replace_text", Replace("One three", "1 3"))], "1 3.", mode);
    }

    [Fact]
    public void A_second_edit_leaves_no_empty_lines()
    {
        Steps("Old Live\r\nNext", [("replace_text", Replace("Old ", "")), ("replace_text", Replace("Live", Blocks))], "Head|\u00B7a|\u00B7b|Next");
        Steps("Old Hello\r\nNext", [("replace_text", Replace("Old ", "")), ("replace_text", Replace("Hello", "\nWorld"))], "World|Next");
        Steps("First\r\nOld", [("replace_text", Replace("Old", "")), ("insert_text", new { text = "New", at_end = true })], "First|New");
        Steps("First\r\nDraft\r\nNext", [("insert_text", new { text = "Mine", after = "First" }), ("replace_text", Replace("Mine", "Yours")), ("replace_text", Replace("Draft", ""))], "First|Yours||Next");
    }

    [Fact]
    public void Blocks_for_text_of_the_chat_itself_stay_out_of_the_table_below() => DocumentToolsTests.With("First\r\nLast", async (editor, call) =>
    {
        var document = editor.Document;
        document.Tables.Create(document.Paragraphs[1].Range.Start, 1, 1);
        call("insert_text", new { text = "Draft", after = "First" });
        call("replace_text", Replace("Draft", "# New"));
        call("replace_text", Replace("First", "# Old"));
        document.Revisions.AcceptAll();
        // The empty line is known: the mark after First came with Draft, and DevExpress would remove it at once.
        Assert.Equal("#Old||#New|[]|Last tables 1 shapes 0", Show(editor));
    }, track: () => true);

    [Fact]
    public void Without_the_switch_the_tracking_of_the_user_stays_as_it_is() => DocumentToolsTests.With("One two three.", async (editor, call) =>
    {
        (editor.Document.TrackChanges.Enabled, editor.Options.Annotations.Author) = (true, "Me");
        call("replace_text", Replace("two", "2"));
        Assert.All(editor.Document.Revisions, r => Assert.Equal("Me", r.Author));
        Assert.True(editor.Document.TrackChanges.Enabled);
    }, track: () => false);

    [Fact]
    public void A_chart_of_the_user_stays_crossed_out_and_one_of_the_chat_is_replaced()
    {
        var ours = true;
        DocumentToolsTests.With("First", async (editor, call) =>
        {
            var document = editor.Document;
            var chart = new { type = "column", title = "T", data = "| x | A |\n|---|---|\n| a | 1 |\n| b | 2 |", at_end = true };
            Assert.StartsWith("Inserted", call("insert_chart", chart));
            Assert.StartsWith("Changed", call("change_chart", new { chart = 1, type = "bar" }));
            Assert.Single(document.Shapes);
            document.Revisions.RejectAll();

            // Now a tracked insertion of the user, with a comment.
            ours = false;
            (document.TrackChanges.Enabled, editor.Options.Annotations.Author) = (true, "Me");
            Assert.StartsWith("Inserted", call("insert_chart", chart));
            document.Comments.Create(document.Shapes[0].Range, "Me");
            ours = true;
            Assert.StartsWith("Changed", call("change_chart", new { chart = 1, type = "bar" }));
            Assert.Equal(2, document.Shapes.Count());
            Assert.Single(document.Comments);
        }, track: () => ours);
    }

    [Fact]
    public void Nothing_is_left_on_when_an_edit_fails_and_text_in_a_header_is_tracked() => DocumentToolsTests.With("First", async (editor, call) =>
    {
        editor.ReadOnly = true;
        Assert.ThrowsAny<Exception>(() => call("replace_text", Replace("First", "x")));
        editor.ReadOnly = false;
        Assert.Equal((false, ""), (editor.Document.TrackChanges.Enabled, editor.Options.Annotations.Author));
        Assert.False(editor.Modified);
        call("replace_text", Replace("First", "x"));
        using var saved = new MemoryStream();
        editor.SaveDocument(saved, DocumentFormat.OpenXml);
        using var other = new RichEditDocumentServer();
        saved.Position = 0;
        other.LoadDocument(saved, DocumentFormat.OpenXml);
        Assert.False(other.Document.TrackChanges.Enabled);
        Assert.Contains(other.Document.Revisions, r => r.Author == DocumentTools.Author);
    }, track: () => true);
}
