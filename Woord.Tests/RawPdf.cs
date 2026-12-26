using System.Drawing;
using System.Globalization;
using System.Text;

namespace Woord.Tests;

/// <summary>Writes a PDF by hand, for what the word processor never exports: scans, form fields, rotated pages.</summary>
static class RawPdf
{
    static string F(double d) => d.ToString("0.##", CultureInfo.InvariantCulture);

    public static string Text(string s, double x, double y, double size = 10, bool hidden = false) =>
        $"BT {(hidden ? 3 : 0)} Tr /F {F(size)} Tf {F(x)} {F(y)} Td ({s}) Tj ET\n";
    public static string Picture(double x, double y, double w, double h) => $"q {F(w)} 0 0 {F(h)} {F(x)} {F(y)} cm /Im Do Q\n";
    public static string Line(double a, double b, double c, double d) => $"{F(a)} {F(b)} m {F(c)} {F(d)} l S\n";

    public static MemoryStream Make(params string[] pages) => Make(null, "", "", [], pages);

    /// <param name="page">Extra entries for every page dictionary.</param>
    /// <param name="objects">Extra objects, numbered from 5.</param>
    public static MemoryStream Make(Bitmap? picture, string page, string catalog, string[] objects, params string[] pages)
    {
        var pdf = new MemoryStream();
        var offsets = new List<long>();
        void Write(string s) => pdf.Write(Encoding.Latin1.GetBytes(s));
        void Add(string s) { offsets.Add(pdf.Position); Write($"{offsets.Count} 0 obj\n{s}\nendobj\n"); }

        Write("%PDF-1.4\n");
        Add($"<</Type/Catalog/Pages 2 0 R{catalog}>>");
        Add($"<</Type/Pages/Count {pages.Length}/Kids[{string.Join(" ", pages.Select((_, i) => $"{5 + objects.Length + 2 * i} 0 R"))}]>>");
        Add("<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>");
        using var image = picture ?? new Bitmap(4, 4);
        var hex = new StringBuilder();
        for (var y = 0; y < image.Height; y++)
            for (var x = 0; x < image.Width; x++) hex.Append(((int)(image.GetPixel(x, y).GetBrightness() * 255)).ToString("X2"));
        Add($"<</Type/XObject/Subtype/Image/Width {image.Width}/Height {image.Height}/ColorSpace/DeviceGray/BitsPerComponent 8"
            + $"/Filter/ASCIIHexDecode/Length {hex.Length + 1}>>stream\n{hex}>\nendstream");
        foreach (var o in objects) Add(o);
        foreach (var content in pages)
        {
            Add($"<</Type/Page/Parent 2 0 R{(page.Contains("MediaBox") ? "" : "/MediaBox[0 0 595 842]")}{page}"
                + (page.Contains("Resources") ? "" : "/Resources<</Font<</F 3 0 R>>/XObject<</Im 4 0 R>>>>") + $"/Contents {offsets.Count + 2} 0 R>>");
            Add($"<</Length {content.Length}>>stream\n{content}\nendstream");
        }
        var table = pdf.Position;
        Write($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets) Write($"{o:0000000000} 00000 n \n");
        Write($"trailer<</Size {offsets.Count + 1}/Root 1 0 R>>\nstartxref\n{table}\n%%EOF");
        pdf.Position = 0;
        return pdf;
    }

    /// <summary>An A4 sheet at 100 dots per inch with lines of text and, when asked, a photo below them.</summary>
    public static Bitmap Sheet(string[] lines, bool photo = false)
    {
        var sheet = new Bitmap(827, 1169);
        using var g = Graphics.FromImage(sheet);
        g.Clear(Color.White);
        using var font = new Font("Times New Roman", 24, GraphicsUnit.Pixel);
        for (var i = 0; i < lines.Length; i++) g.DrawString(lines[i], font, Brushes.Black, 100, 130 + i * 50);
        if (photo)
        {
            g.FillRectangle(Brushes.DimGray, 200, 600, 400, 300);
            g.FillEllipse(Brushes.Black, 250, 650, 150, 150);
        }
        return sheet;
    }
}
