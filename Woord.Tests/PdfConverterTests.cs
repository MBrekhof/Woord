using DevExpress.XtraPrinting;
using DevExpress.XtraRichEdit;
using DevExpress.XtraRichEdit.API.Native;
using Woord.Pdf;

namespace Woord.Tests;

/// <summary>Round trip with the real libraries: document to PDF and back.</summary>
public class PdfConverterTests
{
    static MemoryStream MakePdf(string? password = null)
    {
        using var server = new RichEditDocumentServer();
        var d = server.Document;
        d.AppendText("Annual report\nPlain text with a second word.\n");
        var bold = d.AppendText("Bold words");
        var c = d.BeginUpdateCharacters(bold);
        c.Bold = true;
        d.EndUpdateCharacters(c);
        d.Paragraphs.Append();
        var table = d.Tables.Create(d.Range.End, 2, 2);
        table.ForEachCell((cell, r, k) => d.InsertText(cell.Range.Start, $"r{r}c{k}"));
        var options = new PdfExportOptions();
        if (password != null) options.PasswordSecurityOptions.OpenPassword = password;
        var pdf = new MemoryStream();
        server.ExportToPdf(pdf, options);
        pdf.Position = 0;
        return pdf;
    }

    static RichEditDocumentServer Load(PdfConversion conversion)
    {
        var server = new RichEditDocumentServer();
        server.LoadDocument(conversion.Docx, DocumentFormat.OpenXml);
        return server;
    }

    [Fact]
    public void Text_formatting_and_table_survive_the_round_trip()
    {
        using var pdf = MakePdf();
        using var server = Load(PdfToDocumentConverter.Convert(pdf));
        var d = server.Document;

        Assert.Contains("Plain text with a second word.", server.Text);
        var hit = Assert.Single(d.FindAll("Bold words", SearchOptions.None));
        var c = d.BeginUpdateCharacters(hit);
        Assert.True(c.Bold);
        d.EndUpdateCharacters(c);
        var table = Assert.Single(d.Tables);
        Assert.Equal("r1c1", d.GetText(table[1, 1].ContentRange).Trim());
    }

    [Fact]
    public void Encrypted_pdf_asks_for_a_password_and_opens_with_it()
    {
        using var pdf = MakePdf("secret");
        Assert.Throws<DevExpress.Pdf.PdfIncorrectPasswordException>(() => PdfToDocumentConverter.Convert(pdf));
        pdf.Position = 0;
        Assert.Throws<DevExpress.Pdf.PdfIncorrectPasswordException>(() => PdfToDocumentConverter.Convert(pdf, "wrong"));
        pdf.Position = 0;
        using var server = Load(PdfToDocumentConverter.Convert(pdf, "secret"));
        Assert.Contains("Annual report", server.Text);
    }

    [Fact]
    public void Recognises_a_pdf_by_content_not_by_extension()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, MakePdf().ToArray());
            Assert.True(PdfToDocumentConverter.IsPdf(path));
            File.WriteAllText(path, "A PDF file starts with %PDF- and a version.");
            Assert.False(PdfToDocumentConverter.IsPdf(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Damaged_file_fails_with_an_exception_that_is_not_about_passwords() =>
        Assert.IsNotType<DevExpress.Pdf.PdfIncorrectPasswordException>(Assert.ThrowsAny<Exception>(() =>
            PdfToDocumentConverter.Convert(new MemoryStream("%PDF-1.7 nonsense"u8.ToArray()))));

    static readonly string[] Letter = ["This agreement is made between the parties", "and the total amount due is 4500 euro.", "Signed in Amsterdam on Monday."];

    static int Pictures(RichEditDocumentServer server) => server.Document.Shapes.Count; // inline pictures count as shapes too

    [Fact]
    public void A_stamp_on_a_scan_does_not_stop_the_recognition()
    {
        using var pdf = RawPdf.Make(RawPdf.Sheet(Letter), "", "", [], RawPdf.Picture(0, 0, 595, 842) + RawPdf.Text("DocuSign Envelope ID: 1234", 20, 825, 7));
        var result = PdfToDocumentConverter.Convert(pdf);
        using var server = Load(result);

        Assert.Equal(1, result.RecognizedPages);
        Assert.Contains("4500 euro", server.Text);
        Assert.Single(server.Document.FindAll("1234", SearchOptions.None));
        Assert.Equal(0, Pictures(server));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_photo_on_a_scan_is_cut_out(bool textLayer)
    {
        var layer = textLayer ? string.Concat(Letter.Select((l, i) => RawPdf.Text(l, 72, 842 - 107 - i * 36, 16, hidden: true))) : "";
        using var pdf = RawPdf.Make(RawPdf.Sheet(Letter, photo: true), "", "", [], RawPdf.Picture(0, 0, 595, 842) + layer);
        var result = PdfToDocumentConverter.Convert(pdf);
        using var server = Load(result);

        Assert.Equal(textLayer ? 0 : 1, result.RecognizedPages);
        Assert.Contains("4500 euro", server.Text);
        Assert.Equal(1, Pictures(server));
        var size = server.Document.Shapes[0].Size;
        server.Document.Unit = DevExpress.Office.DocumentUnit.Point;
        Assert.InRange(size.Width / size.Height, 1.2f, 1.45f); // the photo is 400 by 300, the sheet is upright
    }

    static string Read(MemoryStream pdf, out PdfConversion result, out int pictures)
    {
        result = PdfToDocumentConverter.Convert(pdf);
        using var server = Load(result);
        pictures = Pictures(server);
        return server.Text;
    }

    const string Stamp = "DocuSign Envelope ID: 1234";

    [Fact]
    public void A_scan_with_white_margins_and_a_stamp_is_recognised()
    {
        using var pdf = RawPdf.Make(RawPdf.Sheet(Letter), "", "", [], RawPdf.Picture(35, 50, 525, 742) + RawPdf.Text(Stamp, 20, 825, 7));
        Assert.Contains("4500 euro", Read(pdf, out var result, out var pictures));
        Assert.Equal((1, 0), (result.RecognizedPages, pictures));
    }

    [Fact]
    public void A_scan_in_strips_with_a_stamp_is_recognised()
    {
        using var half = RawPdf.Sheet(Letter).Clone(new Rectangle(0, 0, 827, 584), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var pdf = RawPdf.Make(half, "", "", [], RawPdf.Picture(0, 0, 595, 421) + RawPdf.Picture(0, 421, 595, 421) + RawPdf.Text(Stamp, 20, 825, 7));
        Assert.Contains("4500 euro", Read(pdf, out var result, out var pictures));
        Assert.Equal((1, 0), (result.RecognizedPages, pictures));
    }

    [Fact]
    public void A_cover_with_photos_is_not_a_scan()
    {
        var photo = new Bitmap(300, 200);
        using (var g = Graphics.FromImage(photo))
        using (var font = new Font("Arial", 30, GraphicsUnit.Pixel))
        {
            g.Clear(Color.White);
            g.FillRectangle(Brushes.DimGray, 0, 0, 300, 90);
            g.DrawString("STATION WEST", font, Brushes.Black, 20, 130);
        }
        // Two photos with some white between them and a title: 75 percent of the page.
        using var pdf = RawPdf.Make(photo, "", "", [], RawPdf.Picture(20, 30, 555, 340) + RawPdf.Picture(20, 400, 555, 340) + RawPdf.Text("Annual report of the year", 72, 790, 20));
        Assert.Equal("Annual report of the year", Read(pdf, out var result, out var pictures).Trim('\uFFFC', '\r', '\n', ' '));
        Assert.Equal((0, 2), (result.RecognizedPages, pictures));
    }

    [Fact]
    public void A_dark_scan_with_a_stamp_says_that_it_stays_a_picture()
    {
        var dark = RawPdf.Sheet(Letter);
        using (var g = Graphics.FromImage(dark))
        using (var shade = new SolidBrush(Color.FromArgb(140, Color.Black))) g.FillRectangle(shade, 0, 0, dark.Width, dark.Height);
        using var pdf = RawPdf.Make(dark, "", "", [], RawPdf.Picture(0, 0, 595, 842) + RawPdf.Text(Stamp, 20, 825, 7));
        Read(pdf, out var result, out var pictures);
        Assert.Equal(1, pictures);
        Assert.Contains("page 1", Assert.Single(result.Notes));
    }

    [Fact]
    public void A_signature_on_a_scan_is_kept()
    {
        var sheet = RawPdf.Sheet(Letter);
        using (var g = Graphics.FromImage(sheet))
        using (var pen = new Pen(Color.Black, 3))
            g.DrawCurve(pen, [new(120, 420), new(150, 350), new(170, 430), new(200, 360), new(215, 420), new(260, 380), new(290, 425), new(330, 390), new(380, 410)]);
        using var pdf = RawPdf.Make(sheet, "", "", [], RawPdf.Picture(0, 0, 595, 842));
        Assert.Contains("4500 euro", Read(pdf, out _, out var pictures));
        Assert.Equal(1, pictures);
    }

    [Fact]
    public void A_picture_beside_text_stays_on_its_page()
    {
        using var pdf = RawPdf.Make(new Bitmap(40, 40), "", "", [], RawPdf.Text("1", 72, 700), RawPdf.Text("Second page", 72, 700) + RawPdf.Picture(300, 690, 100, 30));
        using var server = Load(PdfToDocumentConverter.Convert(pdf));
        var paragraph = server.Document.Paragraphs.Get(server.Document.FindAll("Second", SearchOptions.None)[0].Start);
        Assert.True(paragraph.Range.Contains(server.Document.Shapes[0].Range.Start));
    }

    [Theory]
    [InlineData("1 0 0 1 72 700", "0 0 200 200", "")]
    [InlineData("1 0 0 1 72 700", "-20 -20 200 200", "")]
    [InlineData("2 0 0 2 72 695", "0 0 200 200", "")]
    [InlineData("1 0 0 1 52 680", "0 0 200 200", "/Matrix[1 0 0 1 20 20]")]
    public void Text_in_a_form_stands_where_it_is_drawn(string place, string box, string matrix)
    {
        const string form = "BT /F 10 Tf 5 5 Td (inside) Tj ET";
        using var pdf = RawPdf.Make(null, "/Resources<</Font<</F 3 0 R>>/XObject<</Fm 5 0 R>>>>", "",
            [$"<</Type/XObject/Subtype/Form/BBox[{box}]{matrix}/Resources<</Font<</F 3 0 R>>>>/Length {form.Length}>>stream\n{form}\nendstream"],
            RawPdf.Text("above", 72, 760) + $"q {place} cm /Fm Do Q " + RawPdf.Text("beside", 300, 705) + RawPdf.Text("below", 72, 600));
        using var server = Load(PdfToDocumentConverter.Convert(pdf));
        Assert.Equal("above|inside\tbeside|below", server.Text.Trim().ReplaceLineEndings("|"));
    }

    [Theory]
    [InlineData("72 690 520 750")]
    [InlineData("-20 -20 595 842")]
    public void Text_in_a_form_that_is_drawn_in_place(string box)
    {
        const string form = "BT /F 10 Tf 72 700 Td (inside) Tj ET"; // no matrix anywhere: the form uses the coordinates of the page
        using var pdf = RawPdf.Make(null, "/Resources<</Font<</F 3 0 R>>/XObject<</Fm 5 0 R>>>>", "",
            [$"<</Type/XObject/Subtype/Form/BBox[{box}]/Resources<</Font<</F 3 0 R>>>>/Length {form.Length}>>stream\n{form}\nendstream"],
            RawPdf.Text("above", 72, 760) + "/Fm Do " + RawPdf.Text("beside", 300, 700) + RawPdf.Text("below", 72, 600));
        using var server = Load(PdfToDocumentConverter.Convert(pdf));
        Assert.Equal("above|inside\tbeside|below", server.Text.Trim().ReplaceLineEndings("|"));
    }

    [Fact]
    public void Text_in_a_form_that_is_turned_back_is_ordinary_text()
    {
        // The form turns its text a quarter to the left, and the page draws the form a quarter to the right.
        const string form = "BT /F 10 Tf 0 1 -1 0 0 0 Tm (Upright text) Tj ET";
        using var pdf = RawPdf.Make(null, "/Resources<</Font<</F 3 0 R>>/XObject<</Fm 5 0 R>>>>", "",
            [$"<</Type/XObject/Subtype/Form/BBox[-20 -20 200 200]/Resources<</Font<</F 3 0 R>>>>/Length {form.Length}>>stream\n{form}\nendstream"],
            "q 0 -1 1 0 72 700 cm /Fm Do Q " + RawPdf.Text("Beside it", 200, 700));
        using var server = Load(PdfToDocumentConverter.Convert(pdf));
        Assert.Equal("Upright text\tBeside it", server.Text.Trim());
    }

    [Fact]
    public void A_photo_with_a_word_in_it_stays_a_photo()
    {
        var photo = new Bitmap(800, 600);
        using (var g = Graphics.FromImage(photo))
        using (var font = new Font("Arial", 40, GraphicsUnit.Pixel))
        {
            g.Clear(Color.SteelBlue);
            g.FillRectangle(Brushes.White, 480, 200, 260, 80);
            g.DrawString("STATION", font, Brushes.Black, 500, 215);
        }
        using var pdf = RawPdf.Make(photo, "", "", [], RawPdf.Picture(60, 200, 470, 350));
        var result = PdfToDocumentConverter.Convert(pdf);
        using var server = Load(result);

        Assert.Equal(1, Pictures(server));
        Assert.Equal(0, result.RecognizedPages);
        Assert.Contains("page 1", Assert.Single(result.Notes));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void A_rotated_scan_is_read_from_top_to_bottom(int rotation)
    {
        // The picture is stored turned the other way, so that the page is upright after its rotation.
        var turned = rotation switch { 0 => "595 0 0 842 0 0", 90 => "0 595 -842 0 842 0", 180 => "-595 0 0 -842 595 842", _ => "0 -595 842 0 0 595" };
        var page = $"/Rotate {rotation}" + (rotation is 90 or 270 ? "/MediaBox[0 0 842 595]" : "");
        using var pdf = RawPdf.Make(RawPdf.Sheet(Letter), page, "", [], $"q {turned} cm /Im Do Q\n");
        using var server = Load(PdfToDocumentConverter.Convert(pdf));

        var at = new[] { "agreement", "4500", "Amsterdam" }.Select(w => server.Text.IndexOf(w, StringComparison.Ordinal)).ToArray();
        Assert.All(at, i => Assert.True(i >= 0, server.Text));
        Assert.Equal(at.Order(), at);
    }

    [Fact]
    public void A_page_with_only_a_drawing_becomes_a_picture()
    {
        using var pdf = RawPdf.Make("100 100 m 200 700 500 100 400 400 c f\n");
        var result = PdfToDocumentConverter.Convert(pdf);
        using var server = Load(result);
        Assert.Equal(1, Pictures(server));
        Assert.Single(result.Notes);
    }

    [Fact]
    public void Text_in_a_font_without_letter_codes_is_recognised()
    {
        const string map = "/CIDInit /ProcSet findresource begin 12 dict begin begincmap /CMapName /X def /CMapType 2 def 1 begincodespacerange <00> <FF> endcodespacerange "
            + "2 beginbfchar <41> <0001> <42> <0002> endbfchar endcmap end end";
        const string page = "BT /H 24 Tf 72 700 Td (ABBA) Tj ET";
        using var pdf = RawPdf.Make(null, "/Resources<</Font<</H 6 0 R>>>>", "",
        [
            $"<</Length {map.Length}>>stream\n{map}\nendstream",
            "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding/ToUnicode 5 0 R>>"
        ], page);
        var result = PdfToDocumentConverter.Convert(pdf);
        using var server = Load(result);
        Assert.Equal(1, result.RecognizedPages);
    }

    [Fact]
    public void Values_of_form_fields_are_part_of_the_text()
    {
        const string appearance = "BT /F 10 Tf 2 5 Td (Jane Doe) Tj ET";
        using var pdf = RawPdf.Make(null, "/Annots[5 0 R 7 0 R 8 0 R]", "/AcroForm<</Fields[5 0 R 7 0 R 8 0 R]/DA(/F 10 Tf 0 g)/DR<</Font<</F 3 0 R>>>>>>",
        [
            "<</Type/Annot/Subtype/Widget/FT/Tx/T(name)/V(Jane Doe)/DA(/F 10 Tf 0 g)/F 4/Rect[150 690 350 710]/AP<</N 6 0 R>>>>",
            $"<</Type/XObject/Subtype/Form/BBox[0 0 200 20]/Resources<</Font<</F 3 0 R>>>>/Length {appearance.Length}>>stream\n{appearance}\nendstream",
            "<</Type/Annot/Subtype/Widget/FT/Tx/T(city)/V(Utrecht)/DA(/F 10 Tf 0 g)/F 4/Rect[150 660 350 680]>>", // not drawn by the producer
            "<</Type/Annot/Subtype/Widget/FT/Btn/T(agree)/V/Yes/AS/Yes/F 4/Rect[150 630 162 642]/AP<</N<</Yes 6 0 R/Off 6 0 R>>>>>>"
        ], RawPdf.Text("Name:", 72, 695) + RawPdf.Text("City:", 72, 665) + RawPdf.Text("Agree:", 72, 633));
        using var server = Load(PdfToDocumentConverter.Convert(pdf));

        var lines = server.Text.Split('\n').Select(l => string.Join(' ', l.Split([' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries))).ToList();
        Assert.Contains("Name: Jane Doe", lines);
        Assert.Contains("City: Utrecht", lines);
        Assert.Contains("Agree: \u2612", lines);
    }

    static string Grid(string name, int rows, int columns, double top)
    {
        var s = "";
        for (var r = 0; r <= rows; r++) s += RawPdf.Line(72, top - r * 20, 72 + columns * 60, top - r * 20);
        for (var c = 0; c <= columns; c++) s += RawPdf.Line(72 + c * 60, top - rows * 20, 72 + c * 60, top);
        for (var r = 0; r < rows; r++) for (var c = 0; c < columns; c++) s += RawPdf.Text($"{name}{r}{c}", 80 + c * 60, top - 14 - r * 20);
        return s;
    }

    [Theory]
    [InlineData(2, 3, false)]
    [InlineData(3, 2, false)]
    [InlineData(3, 3, true)]
    [InlineData(2, 3, true)]
    public void Two_tables_in_a_row_stay_two_tables(int first, int second, bool nextPage)
    {
        var (a, b) = (Grid("a", 2, first, 700), Grid("b", 2, second, 600));
        using var pdf = nextPage ? RawPdf.Make(a, b) : RawPdf.Make(a + b);
        using var server = Load(PdfToDocumentConverter.Convert(pdf));

        var tables = server.Document.Tables;
        Assert.Equal([first, second], tables.Select(t => t.Rows[0].Cells.Count));
        Assert.Equal($"b1{second - 1}", server.Document.GetText(tables[1][1, second - 1].ContentRange).Trim());
    }

    [Fact]
    public void Only_the_page_number_in_a_footer_becomes_a_field()
    {
        using var pdf = RawPdf.Make(Enumerable.Range(1, 3).Select(n =>
            RawPdf.Text($"Version 1 - page {n} of 3", 72, 20) + RawPdf.Text($"Body {new string('q', n)}", 72, 500)).ToArray());
        using var server = Load(PdfToDocumentConverter.Convert(pdf));
        var footer = server.Document.Sections[0].BeginUpdateFooter();
        Assert.Single(footer.Fields);
        Assert.StartsWith("Version 1 - page ", footer.GetText(footer.Range));
        Assert.Equal("PAGE", footer.GetText(footer.Fields[0].CodeRange).Trim());
        server.Document.Sections[0].EndUpdateFooter(footer);
    }

    [Fact]
    public void Cancel_stops_the_conversion()
    {
        using var cancel = new CancellationTokenSource();
        using var pdf = RawPdf.Make(RawPdf.Text("one", 72, 700), RawPdf.Text("two", 72, 700));
        var stop = new Stop(cancel);
        Assert.ThrowsAny<OperationCanceledException>(() => PdfToDocumentConverter.Convert(pdf, null, stop, cancel.Token));
    }

    sealed class Stop(CancellationTokenSource cancel) : IProgress<string>
    {
        public void Report(string value) { if (value.StartsWith("Building")) cancel.Cancel(); }
    }
}
