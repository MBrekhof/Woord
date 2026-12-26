using System.Drawing;
using Woord.Pdf;

namespace Woord.Tests;

/// <summary>Layout analysis on hand-placed text: 6 points per character, 12 points per line.</summary>
public class PdfLayoutTests
{
    static TextAtom Atom(string text, float x, float y, float size = 10, bool bold = false) =>
        new(text, new RectangleF(x, y, text.Length * size * 0.5f, size * 1.2f), y + size, "Arial", size, bold, false, false, false, Color.Black, size * 1.2f);

    static PageContent Page(params TextAtom[] text) => new() { Size = new SizeF(595, 842), Text = [.. text] };

    static List<string> Texts(IEnumerable<Block> blocks) => blocks.OfType<ParagraphBlock>().Select(p => p.Text).ToList();

    [Fact]
    public void Wrapped_lines_become_one_paragraph_and_a_short_line_ends_it()
    {
        var blocks = PdfLayout.Analyze(Page(
            Atom("The quick brown fox jumps over the lazy dog and then it", 72, 100),
            Atom("goes home.", 72, 112),
            Atom("A second paragraph starts here and it also runs on to a", 72, 124),
            Atom("next line.", 72, 136)));

        Assert.Equal(["The quick brown fox jumps over the lazy dog and then it goes home.",
            "A second paragraph starts here and it also runs on to a next line."], Texts(blocks));
    }

    [Fact]
    public void Words_drawn_one_by_one_get_their_spaces_back()
    {
        var blocks = PdfLayout.Analyze(Page(Atom("Hello", 72, 100), Atom("world", 100, 100), Atom("!", 125, 100)));
        Assert.Equal(["Hello world!"], Texts(blocks));
    }

    [Theory]
    [InlineData("a hyphen that breaks the infor-", "mation in two", "a hyphen that breaks the information in two")]
    [InlineData("a solution that is mostly well-", "received by all", "a solution that is mostly well-received by all")]
    public void Hyphen_at_the_end_of_a_line(string first, string second, string expected) =>
        Assert.Equal([expected], Texts(PdfLayout.Analyze(Page(Atom(first, 72, 100), Atom(second, 72, 112)))));

    [Fact]
    public void An_address_keeps_its_lines()
    {
        var blocks = PdfLayout.Analyze(Page(
            Atom("Northwind Traders", 72, 100),
            Atom("One Portals Way, Twin Points WA, 98156", 72, 112),
            Atom("1-206-555-1417", 72, 124),
            Atom("northwind@mail.com", 72, 136)));
        Assert.Equal(4, blocks.Count);
    }

    [Fact]
    public void Centred_lines_that_were_broken_by_hand_stay_apart()
    {
        var blocks = PdfLayout.Analyze(Page(Atom("Steven Buchanan,", 260, 100), Atom("14 Garrett Hill, London, SW1 8JR", 220, 112), Atom(new string('x', 90), 75, 160)));
        Assert.Equal(3, blocks.Count);
    }

    [Fact]
    public void Two_lines_far_apart_are_two_paragraphs() =>
        Assert.Equal(["Chapter One: the introduction", "Body text here"], Texts(PdfLayout.Analyze(Page(Atom("Chapter One: the introduction", 72, 30), Atom("Body text here", 72, 330)))));

    [Fact]
    public void Newspaper_columns_are_read_one_after_the_other()
    {
        var text = new List<TextAtom>();
        for (var i = 0; i < 6; i++)
        {
            text.Add(Atom($"left column line {i} with enough text", 72, 100 + i * 12));
            text.Add(Atom($"right column line {i} with enough tex", 320, 100 + i * 12));
        }
        var all = string.Join(" ", Texts(PdfLayout.Analyze(Page([.. text]))));
        Assert.True(all.IndexOf("left column line 5") < all.IndexOf("right column line 0"), all);
    }

    static void InOrder(string all, params string[] parts)
    {
        var at = parts.Select(p => all.IndexOf(p, StringComparison.Ordinal)).ToArray();
        Assert.True(at.All(i => i >= 0) && at.SequenceEqual(at.Order()), all);
    }

    static string All(PageContent page) => string.Join("|", Texts(PdfLayout.Analyze(page)));

    [Theory]
    [InlineData(8, false)]
    [InlineData(8, true)]
    public void Three_columns_are_read_one_after_the_other(int count, bool title)
    {
        var text = new List<TextAtom>();
        if (title) text.Add(Atom("A title that runs over all of the columns of this page, from one side to the other", 50, 60));
        for (var i = 0; i < count; i++)
            foreach (var (name, x) in new[] { ("aa", 50f), ("bb", 220f), ("cc", 390f) }) text.Add(Atom($"{name}{i} words in this column {new string('x', i % 3)}", x, 100 + i * 12));
        InOrder(All(Page([.. text])), "aa0", $"aa{count - 1}", "bb0", $"bb{count - 1}", "cc0", $"cc{count - 1}");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void The_last_page_of_an_article_may_have_a_short_second_column(int count)
    {
        var text = Enumerable.Range(0, 12).Select(i => Atom($"left column line {i:00} with enough text", 72, 100 + i * 12)).ToList();
        for (var i = 0; i < count; i++) text.Add(Atom($"right column line {i} with enough tex", 320, 100 + i * 12));
        InOrder(All(Page([.. text])), "line 00", "line 11", "right column line 0");
    }

    [Fact]
    public void A_date_beside_an_address_stays_beside_it()
    {
        var all = All(Page(
            Atom("Northwind Traders Limited", 72, 100), Atom("Amsterdam, 26 December 2026", 380, 100),
            Atom("One Portals Way, Twin Points", 72, 112), Atom("Our reference: 2026-INV-0042", 380, 112),
            Atom("98156 Washington, America", 72, 124), Atom("northwind@mail.example.com", 72, 136)));
        Assert.Contains("Northwind Traders Limited\tAmsterdam, 26 December 2026", all);
        Assert.Contains("One Portals Way, Twin Points\tOur reference: 2026-INV-0042", all);
    }

    [Fact]
    public void Remarks_in_the_last_column_of_a_table_stay_in_their_row()
    {
        var text = new List<TextAtom>();
        for (var i = 0; i < 6; i++)
        {
            text.Add(Atom($"A-{i}0", 72, 100 + i * 12));
            text.Add(Atom($"Description of the article {i}", 145, 100 + i * 12));
            if (i < 2) text.Add(Atom($"Delivered later than asked {i}", 380, 100 + i * 12));
        }
        Assert.Contains("A-10\tDescription of the article 1\tDelivered later than asked 1", All(Page([.. text])));
    }

    [Fact]
    public void A_full_page_with_a_line_that_ends_just_before_the_second_column()
    {
        // The line above is a little wider than the first column.
        var text = new List<TextAtom> { Atom(new string('t', 74), 72, 40, 6) };
        for (var i = 0; i < 70; i++)
        {
            text.Add(Atom($"left column line {i:000} with enough text in it to fill up the column", 72, 60 + i * 7, 6));
            text.Add(Atom($"right column line {i:000} with enough text in it to fill the column", 300, 60 + i * 7, 6));
        }
        InOrder(All(Page([.. text])), "left column line 000", "left column line 069", "right column line 000");
    }

    [Fact]
    public void A_full_page_with_a_title_above_two_columns()
    {
        var text = new List<TextAtom> { Atom("A title that runs over both of the columns of this page, from one side to the other", 72, 40, 9) };
        for (var i = 0; i < 105; i++)
        {
            text.Add(Atom($"left column line {i:000} with enough text", 72, 60 + i * 7, 6));
            text.Add(Atom($"right column line {i:000} with enough tex", 320, 60 + i * 7, 6));
        }
        var watch = System.Diagnostics.Stopwatch.StartNew();
        InOrder(All(Page([.. text])), "A title", "left column line 000", "left column line 104", "right column line 000");
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(3), $"{watch.Elapsed}");
    }

    [Fact]
    public void A_table_without_lines_keeps_its_rows()
    {
        var text = new List<TextAtom>();
        foreach (var (i, amount) in new[] { "120.00", "\u2013", "80.50", "\u2013", "12.00" }.Index())
        {
            text.Add(Atom($"{i + 1}. Item number {i + 1}", 72, 100 + i * 12));
            text.Add(Atom(amount, 400, 100 + i * 12));
        }
        Assert.Contains("2. Item number 2\t\u2013|", All(Page([.. text])));
    }

    [Fact]
    public void A_nested_list_keeps_its_marks_with_the_text()
    {
        var text = new List<TextAtom>();
        foreach (var (i, sub) in new[] { false, true, true, false, true, true }.Index())
        {
            text.Add(Atom(sub ? "\u25E6" : "\u2022", sub ? 108 : 72, 100 + i * 12));
            text.Add(Atom($"item {i} of the list", sub ? 144 : 108, 100 + i * 12));
        }
        var blocks = PdfLayout.Analyze(Page([.. text]));
        Assert.Equal(["\u2022 item 0 of the list", "\u25E6 item 1 of the list"], Texts(blocks).Take(2).Select(t => t.Replace('\t', ' ')));
    }

    [Fact]
    public void Contents_with_dots_keep_their_lines()
    {
        TextAtom Entry(string name, int page, int row) => Atom(name.PadRight(78, '.') + $"{page,2}", 72, 100 + row * 12);
        var blocks = PdfLayout.Analyze(Page(Entry("Introduction ", 3, 0), Entry("Methodology ", 8, 1), Entry("2.1 Background ", 9, 2), Entry("2.2 Scope ", 10, 3), Entry("Conclusion ", 14, 4)));
        Assert.Equal(5, blocks.Count);
    }

    [Fact]
    public void A_mark_without_a_letter_at_the_page_break_does_not_stop_the_conversion()
    {
        var one = PdfLayout.Analyze(Page(Atom("Text on page one and", 72, 100), Atom("\u0001", 72, 700)));
        var two = PdfLayout.Analyze(Page(Atom("\u0002", 72, 72), Atom("more text", 72, 100)));
        PdfLayout.JoinAcrossPages(one, two);
        Assert.Contains("Text on page one and", Texts(one)[0]);
    }

    [Fact]
    public void Ruling_lines_become_a_table_with_the_text_in_its_cells()
    {
        var page = Page(Atom("a1", 80, 105), Atom("b1", 180, 105), Atom("a2", 80, 125), Atom("b2", 180, 125));
        foreach (var y in new[] { 100, 120, 140 }) page.Rules.Add(new RuleLine(72, y, 272, y));
        foreach (var x in new[] { 72, 172, 272 }) page.Rules.Add(new RuleLine(x, 100, x, 140));

        var table = Assert.IsType<TableBlock>(Assert.Single(PdfLayout.Analyze(page)));
        Assert.Equal(["a1", "b1", "a2", "b2"], table.Cells.SelectMany(c => Texts(c.Content)));
    }

    [Fact]
    public void Columns_without_lines_become_tabs()
    {
        var blocks = PdfLayout.Analyze(Page(Atom("Phone:", 72, 100), Atom("030-0074321", 200, 100)));
        var row = Assert.IsType<ParagraphBlock>(Assert.Single(blocks));
        Assert.Equal("Phone:\t030-0074321", row.Text);
        Assert.Equal(128, Assert.Single(row.TabStops), 1f);
    }

    [Fact]
    public void A_footnote_mark_is_raised_and_stays_with_its_word()
    {
        var mark = Atom("1", 98, 99, size: 6);
        var block = Assert.IsType<ParagraphBlock>(Assert.Single(PdfLayout.Analyze(Page(Atom("Hello", 72, 100), mark))));
        Assert.Equal("Hello1", block.Text);
        Assert.Equal(1, block.Runs[^1].Style.Script);
    }

    [Fact]
    public void Repeating_headers_and_page_numbers_leave_the_body()
    {
        var pages = Enumerable.Range(1, 3).Select(n => Page(
            Atom("Annual report", 72, 30), Atom($"Body of page {n} is different {new string('x', n)}", 72, 300), Atom($"Page {n}", 280, 800))).ToList();
        var (header, footer) = PdfLayout.TakeRunningText(pages);

        Assert.Equal("Annual report", Assert.Single(header).Text);
        Assert.Equal($"Page {PdfLayout.PageNumber}", Assert.Single(footer).Text);
        Assert.All(pages, p => Assert.StartsWith("Body", Assert.Single(p.Text).Text));
    }

    [Theory]
    [InlineData("Invoice 1001", "Invoice 1002", "Invoice 1003", "Invoice 1004")]
    [InlineData("Chapter One", "Chapter One", "Chapter Two", "Chapter Two")]
    public void Headers_that_differ_stay_on_their_page(params string[] headers)
    {
        var pages = headers.Select((h, i) => Page(Atom(h, 72, 30), Atom($"Body {new string('q', i + 1)}", 72, 300))).ToList();
        var (header, footer) = PdfLayout.TakeRunningText(pages);
        Assert.Empty(header.Concat(footer));
        Assert.Equal(headers, pages.Select(p => p.Text[0].Text));
    }

    [Fact]
    public void A_chapter_title_does_not_become_the_header_of_the_next_chapter()
    {
        string[] headers = ["Chapter One", "Chapter One", "Chapter Two"];
        var pages = headers.Select((h, i) => Page(Atom(h, 72, 30), Atom($"Body {new string('q', i + 1)}", 72, 300))).ToList();
        Assert.Empty(PdfLayout.TakeRunningText(pages).Header);
        Assert.Equal(headers, pages.Select(p => p.Text[0].Text));
    }

    [Fact]
    public void The_header_row_of_a_table_stays_in_the_table()
    {
        var pages = Enumerable.Range(0, 3).Select(n =>
        {
            var page = Page(Atom("Description", 80, 78), Atom("Price", 280, 78), Atom($"Thing {new string('x', n)}", 80, 102), Atom($"{n}.50", 280, 102));
            foreach (var y in new[] { 72, 96, 120 }) page.Rules.Add(new RuleLine(72, y, 472, y));
            foreach (var x in new[] { 72, 272, 472 }) page.Rules.Add(new RuleLine(x, 72, x, 120));
            return page;
        }).ToList();
        Assert.Empty(PdfLayout.TakeRunningText(pages).Header);
        Assert.All(pages, p => Assert.Equal(4, p.Text.Count));
    }

    [Fact]
    public void A_table_inside_a_cell_keeps_its_text_once()
    {
        var page = Page(Atom("n1", 90, 113), Atom("n2", 180, 113), Atom("n3", 90, 133), Atom("n4", 180, 133), Atom("outer", 290, 130));
        void Grid(float[] xs, float[] ys)
        {
            foreach (var y in ys) page.Rules.Add(new RuleLine(xs[0], y, xs[^1], y));
            foreach (var x in xs) page.Rules.Add(new RuleLine(x, ys[0], x, ys[^1]));
        }
        Grid([72, 272, 472], [100, 200]);
        Grid([80, 170, 260], [110, 130, 150]);
        var texts = PdfLayout.Analyze(page).OfType<TableBlock>().SelectMany(t => t.Cells).SelectMany(c => Texts(c.Content));
        Assert.Equal(["n1", "n2", "n3", "n4", "outer"], texts.Order());
    }

    [Fact]
    public void A_drawing_with_very_many_lines_does_not_hang()
    {
        var page = Page(Atom("Map", 72, 100));
        for (var i = 0; i < 100_000; i++) page.Rules.Add(new RuleLine(i % 200 * 12, i / 200 * 12, i % 200 * 12 + 4, i / 200 * 12));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal(["Map"], Texts(PdfLayout.Analyze(page)));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), watch.Elapsed.ToString());
    }

    [Fact]
    public void A_sentence_that_crosses_the_page_is_joined()
    {
        var one = PdfLayout.Analyze(Page(Atom("This sentence starts on page one and", 72, 700)));
        var two = PdfLayout.Analyze(Page(Atom("ends on page two.", 72, 72)));
        Assert.True(PdfLayout.JoinAcrossPages(one, two));
        Assert.Empty(two);
        Assert.Equal(["This sentence starts on page one and ends on page two."], Texts(one));
    }

    [Theory]
    [InlineData("certi\uFB01 ed", "certified")]
    [InlineData("o\uFB03ce", "office")]
    [InlineData("sta\uFB00 and", "staff and")]
    [InlineData("\uF0B7 item", "\u2022 item")]
    public void Ligatures_and_symbol_bullets_become_plain_text(string raw, string expected) =>
        Assert.Equal([expected], Texts(PdfLayout.Analyze(Page(Atom(raw, 72, 100)))));
}
