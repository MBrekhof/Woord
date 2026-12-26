using System.Drawing.Text;
using System.Numerics;
using System.Reflection;
using DevExpress.Docs.Ocr;
using DevExpress.Docs.Pdf;
using DevExpress.Drawing;
using DevExpress.Office;
using DevExpress.XtraRichEdit;
using DevExpress.XtraRichEdit.API.Native;

namespace Woord.Pdf;

public sealed record PdfConversion(byte[] Docx, int Pages, int RecognizedPages, IReadOnlyList<string> Notes);

/// <summary>
/// Converts a PDF to an editable document. DevExpress has no PDF import for the word processor, so the text, pictures
/// and ruling lines are read with the PDF Document API, <see cref="PdfLayout"/> rebuilds the structure and this class
/// writes the result with the word processing API. Pages without text are scans and go through OCR.
/// </summary>
public static class PdfToDocumentConverter
{
    /// <summary>The RichEditControl happily loads a PDF as garbage text, so recognise it before loading.</summary>
    public static bool IsPdf(string path)
    {
        using var stream = File.OpenRead(path);
        var head = new byte[1024]; // the header may be preceded by junk, readers look in the first KB
        var read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        var at = head.AsSpan(0, read).IndexOf("%PDF-"u8);
        // Without the name to go by, it has to be at the start: a text about PDF files can mention it too.
        return at == 0 || at > 0 && (Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase)
            || head.AsSpan(0, at).IndexOfAnyExcept("\uFEFF \t\r\n"u8) < 0);
    }

    public static PdfConversion Convert(Stream pdf, string? password = null, IProgress<string>? progress = null,
        CancellationToken cancellation = default)
    {
        using var document = password == null ? new PdfDocument(pdf) : new PdfDocument(pdf, password);
        var notes = new List<string>();
        var pages = new List<PageContent>();
        List<int> scans = [], layered = [];
        for (var i = 0; i < document.Pages.Count; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            progress?.Report($"Reading page {i + 1} of {document.Pages.Count}");
            var content = ReadPage(document.Pages[i]);
            pages.Add(content);
            var visible = content.Characters - content.HiddenCharacters;
            var scanned = IsSheet(content, visible);
            if (scanned && content.HiddenCharacters > visible) layered.Add(i);
            // A stamp or an envelope number on a scan is real text; it does not make the page a text page.
            else if (content.Characters == 0 ? content.Pictures.Count > 0 || content.HasUnreadable : scanned && visible < 200) scans.Add(i);
        }

        var kept = new List<int>(); // pages that stay pictures
        var recognized = scans.Count == 0 ? 0 : Recognize(document, pages, scans, kept, notes, progress, cancellation);
        foreach (var i in layered)
        {
            cancellation.ThrowIfCancellationRequested();
            progress?.Report($"Reading scanned page {i + 1}");
            using var render = Render(document, i);
            if (ReplaceScan(render, pages[i], pages[i].Text)) continue;
            pages[i].Text.Clear();
            kept.Add(i);
        }
        foreach (var group in kept.Order().GroupBy(i => pages[i].Text.Count > 0))
        {
            var numbers = string.Join(", ", group.Select(i => i + 1));
            notes.Add(group.Key ? $"Any text in the picture on page {numbers} was not read." : $"No text found on page {numbers}, kept as a picture.");
        }

        progress?.Report("Building the document");
        var running = PdfLayout.TakeRunningText(pages);
        var blocks = new List<List<Block>>();
        foreach (var page in pages)
        {
            cancellation.ThrowIfCancellationRequested();
            blocks.Add(PdfLayout.Analyze(page));
        }
        PdfLayout.MarkHeadings(blocks.SelectMany(b => b));
        return new PdfConversion(new Writer(pages, running, cancellation).Write(blocks), pages.Count, recognized, notes);
    }

    // ---------------------------------------------------------------- reading

    const float Full = 0.85f;

    /// <summary>The part of the page that a picture covers.</summary>
    static float Share(PictureAtom picture, PageContent page)
    {
        var box = RectangleF.Intersect(picture.Box, new RectangleF(PointF.Empty, page.Size));
        return box.Width * box.Height / (page.Size.Width * page.Size.Height);
    }

    /// <summary>
    /// Whether the pictures are a scanned sheet: one that fills the page, or strips without any white between them, which
    /// two photos on a cover do have. A sheet may have margins when only a few words (a stamp) stand beside it.
    /// </summary>
    static bool IsSheet(PageContent page, int visible)
    {
        if (page.Pictures.Any(p => Share(p, page) > Full)) return true;
        if (page.Pictures.Count == 0) return false;
        var all = page.Pictures.Select(p => p.Box).Aggregate(RectangleF.Union);
        var share = Share(new PictureAtom(all, Array.Empty<byte>()), page);
        if (page.Pictures.Sum(p => Share(p, page)) < share * 0.99f) return false;
        return share > Full || visible < 80 && all.Width > page.Size.Width * Full && all.Height > page.Size.Height * Full;
    }

    /// <summary>PDF space has its origin bottom-left; ours is top-left, after page rotation.</summary>
    static (Matrix3x2 ToPage, SizeF Size) Space(Page page)
    {
        var crop = RectangleF.Intersect(page.CropBox, page.MediaBox);
        if (crop.Width <= 0 || crop.Height <= 0) crop = page.MediaBox;
        return page.Rotation.ToString() switch
        {
            var r when r.Contains("270") => (new Matrix3x2(0, -1, -1, 0, crop.Bottom, crop.Right), new SizeF(crop.Height, crop.Width)),
            var r when r.Contains("180") => (new Matrix3x2(-1, 0, 0, 1, crop.Right, -crop.Y), crop.Size),
            var r when r.Contains("90") => (new Matrix3x2(0, 1, 1, 0, -crop.Y, -crop.X), new SizeF(crop.Height, crop.Width)),
            _ => (new Matrix3x2(1, 0, 0, -1, -crop.X, crop.Bottom), crop.Size)
        };
    }

    static PageContent ReadPage(Page page)
    {
        var (toPage, size) = Space(page);
        var content = new PageContent { Size = size };
        Read(page.Fragments, toPage, content, depth: 0);
        foreach (var annotation in page.Annotations)
            if (!annotation.Hidden && !annotation.NoView) ReadAnnotation(annotation, toPage, content);
        return content;
    }

    /// <summary>Values of form fields, text boxes and stamps are not in the page itself but lie on top of it.</summary>
    static void ReadAnnotation(BaseAnnotation annotation, Matrix3x2 toPage, PageContent content)
    {
        switch (annotation)
        {
            case CheckBoxWidgetAnnotation box:
                AddValue((box.FormField as CheckBoxField)?.Checked == true ? "\u2612" : "\u2610", "Segoe UI Symbol");
                return;
            case RadioGroupItemWidgetAnnotation radio:
                AddValue(radio.Selected ? "\u25C9" : "\u25CB", "Segoe UI Symbol");
                return;
            case ButtonWidgetAnnotation or not (WidgetAnnotation or FreeTextAnnotation or RubberStampAnnotation):
                return;
        }

        int characters = content.Characters, pictures = content.Pictures.Count, rules = content.Rules.Count;
        if (annotation.Appearance?.Normal?.DefaultForm is { } form)
        {
            // The appearance is stretched so that its box fits the rectangle of the annotation.
            var matrix = form.Matrix is { } dx ? ToMatrix(dx) : Matrix3x2.Identity;
            var box = Bounds(form.Bounds, matrix);
            if (box.Width > 0 && box.Height > 0)
                Read(form.Fragments, matrix * Matrix3x2.CreateTranslation(-box.X, -box.Y)
                    * Matrix3x2.CreateScale(annotation.Bounds.Width / box.Width, annotation.Bounds.Height / box.Height)
                    * Matrix3x2.CreateTranslation(annotation.Bounds.X, annotation.Bounds.Y) * toPage, content, depth: 1);
            content.Rules.RemoveRange(rules, content.Rules.Count - rules); // the border of a field is not a table
        }
        if (content.Characters > characters || content.Pictures.Count > pictures) return;
        AddValue((annotation as WidgetAnnotation)?.FormField switch
        {
            TextBoxField text => text.Value,
            ListBoxField list => string.Join(", ", list.SelectedValues),
            ChoiceField choice => choice.Items.FirstOrDefault(i => i.ExportValue == choice.Value)?.DisplayValue ?? choice.Value,
            _ => annotation is FreeTextAnnotation ? annotation.Content : null
        }, "Arial");

        void AddValue(string? value, string font)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            var area = Bounds(annotation.Bounds, toPage);
            var lines = value.ReplaceLineEndings("\n").Split('\n');
            var height = area.Height / lines.Length;
            var size = Math.Clamp(height / 1.3f, 6, 11);
            for (var i = 0; i < lines.Length; i++)
            {
                var line = new RectangleF(area.X, area.Y + i * height + (height - size * 1.2f) / 2, area.Width, size * 1.2f);
                content.Add(new TextAtom(lines[i], line, line.Y + size, font, size, false, false, false, false, Color.Black, line.Height));
            }
        }
    }

    static void Read(IEnumerable<PageFragment> fragments, Matrix3x2 toPage, PageContent content, int depth)
    {
        foreach (var fragment in fragments)
            switch (fragment)
            {
                case MarkedContentGroup group:
                    Read(group.Fragments, toPage, content, depth);
                    break;
                case FormFragment { FormTemplate: { } template } form when depth < 8:
                    var m = template.Matrix is { } dx ? ToMatrix(dx) : Matrix3x2.Identity;
                    Read(template.Fragments, m * FormPlacement(form) * toPage, content, depth + 1);
                    break;
                case TextFragment text:
                    ReadText(text, toPage, content);
                    break;
                case ImageFragment { Image: { } image } picture:
                    var box = Bounds(new RectangleF(0, 0, 1, 1), Placement(picture) * toPage);
                    if (box.Width <= 3 || box.Height <= 3) break;
                    var atom = new PictureAtom(box, image);
                    content.Pictures.Add(atom);
                    if (Share(atom, content) > Full) content.HiddenCharacters = content.Characters; // it lies on top of the text so far
                    break;
                case PathFragment path:
                    content.HasUnreadable = true;
                    ReadRules(path, Placement(path) * toPage, content.Rules);
                    break;
            }
    }

    static void ReadText(TextFragment text, Matrix3x2 toPage, PageContent content)
    {
        // Some fonts do not say which letters their glyphs are: drawn text that cannot be read, so it needs recognition.
        if (PageContent.Count(text.Text ?? "") == 0 && (string.IsNullOrEmpty(text.Text) || !string.IsNullOrWhiteSpace(text.Text))) content.HasUnreadable = true;
        if (string.IsNullOrEmpty(text.Text)) return;
        var metrics = text.Measure();
        var box = Bounds(metrics.BoundingBox, toPage);
        var baseline = Vector2.Transform(new Vector2(text.Location.X, text.Location.Y), toPage).Y;
        var scale = (float)Math.Abs(text.ScaleY == 0 ? 1 : text.ScaleY) * ScaleOf(toPage);
        // As it ends up on the page: the page, and the forms the text is in, may be turned as well.
        var (sin, cos) = Math.SinCos(text.RotationAngle * Math.PI / 180);
        var direction = Vector2.TransformNormal(new((float)cos, (float)sin), toPage);
        var angle = (Math.Atan2(-direction.Y, direction.X) * 180 / Math.PI + 360) % 360;
        // Watermarks and side notes: their bounding box is far taller than a line, so give them a line of their own.
        if (angle is > 5 and < 355)
        {
            var height = (float)text.FontSize * scale * 1.3f;
            box = new RectangleF(box.X, box.Bottom - height, box.Width, height);
            baseline = box.Bottom;
        }
        else if (metrics.LineHeight > 0)
        {
            // The bounding box covers accents and descenders of the whole font; a line box gives truer white space.
            var line = metrics.LineHeight * scale;
            box = new RectangleF(box.X, baseline - line * 0.78f, box.Width, line);
        }
        var style = text.Font?.Style ?? TextFontStyle.Regular;
        if (text.TextRenderingMode == TextRenderingMode.Invisible) content.HiddenCharacters += PageContent.Count(text.Text);
        content.Add(new TextAtom(text.Text, box, baseline,
            Fonts.Resolve(text.Font?.FamilyName, text.Font?.BaseFont), Math.Clamp((float)text.FontSize * scale, 1, 400),
            style.HasFlag(TextFontStyle.Bold), style.HasFlag(TextFontStyle.Italic), text.Underline, text.Strikeout,
            ToColor(text.ForegroundFill), metrics.LineHeight * scale));
    }

    static void ReadRules(PathFragment path, Matrix3x2 toPage, List<RuleLine> rules)
    {
        foreach (var figure in path.Paths)
        {
            var points = new List<Vector2> { Point(figure.StartPoint, toPage) };
            var straight = true;
            foreach (var segment in figure.Segments)
            {
                straight &= segment.GetType() == typeof(GraphicsPathSegment) || segment.GetType().Name.Contains("Line");
                points.Add(Point(segment.EndPoint, toPage));
            }
            if (!straight || points.Count < 2 || points.Count > 8) continue;

            float left = points.Min(p => p.X), right = points.Max(p => p.X), top = points.Min(p => p.Y), bottom = points.Max(p => p.Y);
            if (right - left < 3 || bottom - top < 3) // a thin filled box or a single stroke is a line
            {
                if (right - left + bottom - top > 5)
                    rules.Add(right - left > bottom - top
                        ? new RuleLine(left, (top + bottom) / 2, right, (top + bottom) / 2)
                        : new RuleLine((left + right) / 2, top, (left + right) / 2, bottom));
            }
            else if (path.Action != PathShapeAction.Fill)
            {
                if (figure.Closed) points.Add(points[0]);
                for (var i = 1; i < points.Count; i++)
                {
                    var (a, b) = (points[i - 1], points[i]);
                    if (Math.Abs(a.X - b.X) < 1 || Math.Abs(a.Y - b.Y) < 1) rules.Add(new RuleLine(a.X, a.Y, b.X, b.Y));
                }
            }
        }
    }

    static Vector2 Point(PointF p, Matrix3x2 m) => Vector2.Transform(new Vector2(p.X, p.Y), m);

    static Matrix3x2 Placement(VisualFragment f) =>
        Matrix3x2.CreateScale((float)f.ScaleX, (float)f.ScaleY)
        * Matrix3x2.CreateRotation((float)(f.RotationAngle * Math.PI / 180))
        * Matrix3x2.CreateTranslation(f.Location.X, f.Location.Y);

    /// <summary>
    /// DevExpress 26.2.3 puts the corner of the form's own box in Location, where the place on the page should be. The
    /// matrix it read is only in internal members. When a later version no longer has those, Location is used again.
    /// </summary>
    static Matrix3x2 FormPlacement(FormFragment form)
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var element = typeof(FormFragment).GetProperty("FormElement", Any)?.GetValue(form);
        var state = element?.GetType().GetProperty("GraphicsState", Any)?.GetValue(element);
        if (state?.GetType().GetProperty("Transform", Any) is not { } transform) return Placement(form);
        return transform.GetValue(state) is DevExpress.Pdf.PdfTransformationMatrix m
            ? new Matrix3x2((float)m.A, (float)m.B, (float)m.C, (float)m.D, (float)m.E, (float)m.F)
            : Matrix3x2.Identity; // no matrix: the form is drawn in the coordinates of the page
    }

    static Matrix3x2 ToMatrix(DXMatrix m)
    {
        var e = m.Elements;
        return new Matrix3x2(e[0], e[1], e[2], e[3], e[4], e[5]);
    }

    static float ScaleOf(Matrix3x2 m) => MathF.Sqrt(Math.Abs(m.GetDeterminant()));

    static RectangleF Bounds(RectangleF r, Matrix3x2 m)
    {
        Vector2[] corners = [Point(new(r.Left, r.Top), m), Point(new(r.Right, r.Top), m), Point(new(r.Left, r.Bottom), m), Point(new(r.Right, r.Bottom), m)];
        return RectangleF.FromLTRB(corners.Min(c => c.X), corners.Min(c => c.Y), corners.Max(c => c.X), corners.Max(c => c.Y));
    }

    static Color ToColor(Fill? fill)
    {
        var c = (fill as DevExpress.Docs.Pdf.SolidFill)?.Color?.Components;
        var color = c switch
        {
            [var g] => Rgb(g, g, g),
            [var r, var g, var b] => Rgb(r, g, b),
            [var cy, var ma, var ye, var k] => Rgb((1 - cy) * (1 - k), (1 - ma) * (1 - k), (1 - ye) * (1 - k)),
            _ => Color.Black
        };
        // Backgrounds are not converted, so white text on a dark bar would become invisible.
        return color.GetBrightness() > 0.85f ? Color.Black : color;
        static Color Rgb(double r, double g, double b) => Color.FromArgb(Byte(r), Byte(g), Byte(b));
        static int Byte(double v) => (int)Math.Round(Math.Clamp(v, 0, 1) * 255);
    }

    // ---------------------------------------------------------------- OCR

    static int Recognize(PdfDocument document, List<PageContent> pages, List<int> scans, List<int> kept, List<string> notes,
        IProgress<string>? progress, CancellationToken cancellation)
    {
        OcrEngine? engine = null;
        DocTrOcrProvider? provider = null;
        var (done, failed) = (0, false);
        try
        {
            foreach (var index in scans)
            {
                cancellation.ThrowIfCancellationRequested();
                progress?.Report($"Recognising scanned page {index + 1}");
                var page = pages[index];
                List<TextAtom> found = [];
                try
                {
                    if (!failed) engine ??= new OcrEngine(provider = new DocTrOcrProvider());
                    if (engine != null) found = ReadScan(engine, document, index, page, cancellation);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    notes.Add($"Text recognition failed: {e.Message}");
                    engine = null;
                    failed = true;
                }

                using var render = Render(document, index);
                if (found.Count > 0 && ReplaceScan(render, page, found)) { done++; continue; }
                if (page.Pictures.Count == 0) // only a drawing, which cannot be converted
                {
                    if (ScanPictures.IsBlank(render)) continue;
                    page.Pictures.Add(Cut(render, page, new RectangleF(PointF.Empty, page.Size)));
                }
                kept.Add(index);
            }
            return done;
        }
        finally { provider?.Dispose(); }
    }

    static List<TextAtom> ReadScan(OcrEngine engine, PdfDocument document, int index, PageContent page, CancellationToken cancellation)
    {
        var (toPage, _) = Space(document.Pages[index]);
        var result = engine.RecognizePdfDocument(document, new PdfDocumentRecognitionOptions(), cancellation, [index]);
        var lines = result.PageResults.SelectMany(p => p.TextFragments).SelectMany(f => f.Lines)
            .Select(l => (l.Text, Box: Bounds(l.Bounds, toPage), Doubtful: l.Words.All(w => w.Confidence < 0.3f))) // the confidence of a line is that of its worst word
            // Real text on top of the scan is read a second time.
            .Where(l => PageContent.Count(l.Text) > 0 && !page.Text.Any(t => PageContent.Count(t.Text) > 0 && Middle(l.Box, t.Box)))
            .Select(l => (l.Text, l.Box, l.Doubtful, Size: SizeByWidth(l.Text, l.Box.Width))).ToList();
        var usual = lines.Count == 0 ? 0 : lines.Select(l => l.Size).Order().ElementAt(lines.Count / 2);
        // Small differences are noise in the scan, not a different font size.
        return lines.Select(l => new TextAtom(l.Text, l.Box, l.Box.Bottom - l.Box.Height * 0.2f, OcrFont,
            Math.Abs(l.Size - usual) < usual * 0.25f ? usual : l.Size, false, false, false, false, Color.Black) { Doubtful = l.Doubtful }).ToList();

        static bool Middle(RectangleF line, RectangleF text) =>
            text.Contains(line.X + line.Width / 2, line.Y + line.Height / 2) || line.Contains(text.X + text.Width / 2, text.Y + text.Height / 2);
    }

    /// <summary>
    /// Puts text in the place of the picture of a page, and cuts out what the text does not cover. False when no text
    /// is left outside those pictures: then the page is a picture and stays one.
    /// </summary>
    static bool ReplaceScan(Bitmap render, PageContent page, List<TextAtom> found)
    {
        var text = page.Text.Union(found).ToList();
        if (ScanPictures.Find(render, page.Size, [.. text.Where(t => !t.Doubtful).Select(t => t.Box)]) is not { } areas) return false;
        bool Outside(TextAtom t) => !areas.Any(a => a.Contains(t.Box.X + t.Box.Width / 2, t.Box.Y + t.Box.Height / 2));
        if (!found.Any(t => PageContent.Count(t.Text) > 0 && Outside(t))) return false;
        page.Pictures.Clear();
        page.Pictures.AddRange(areas.Select(a => Cut(render, page, a)));
        page.Text.Clear();
        foreach (var t in text.Where(Outside)) page.Add(t);
        return true;
    }

    static Bitmap Render(PdfDocument document, int page)
    {
        using var image = document.ExportToImages(new ImageExportOptions { Resolution = 150 }, [page])[0];
        using var stream = new MemoryStream();
        image.Save(stream, DXImageFormat.Png);
        using var bitmap = new Bitmap(stream);
        return new Bitmap(bitmap); // a copy, the original needs its stream
    }

    static PictureAtom Cut(Bitmap render, PageContent page, RectangleF area)
    {
        float x = render.Width / page.Size.Width, y = render.Height / page.Size.Height;
        var source = Rectangle.Intersect(new Rectangle(0, 0, render.Width, render.Height),
            Rectangle.FromLTRB((int)(area.X * x), (int)(area.Y * y), (int)MathF.Ceiling(area.Right * x), (int)MathF.Ceiling(area.Bottom * y)));
        using var part = render.Clone(source, render.PixelFormat);
        using var stream = new MemoryStream();
        part.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
        return new PictureAtom(area, stream.ToArray());
    }

    const string OcrFont = "Times New Roman";

    static float SizeByWidth(string text, float width)
    {
        using var bitmap = new Bitmap(1, 1);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.PageUnit = GraphicsUnit.Point;
        using var font = new Font(OcrFont, 10);
        var measured = graphics.MeasureString(text, font, PointF.Empty, StringFormat.GenericTypographic).Width;
        return measured <= 0 ? 11 : Math.Clamp(MathF.Round(width / measured * 10), 6, 72);
    }

    // ---------------------------------------------------------------- writing

    sealed class Writer(List<PageContent> pages, (List<TextAtom> Header, List<TextAtom> Footer) running,
        CancellationToken cancellation)
    {
        public byte[] Write(List<List<Block>> pageBlocks)
        {
            using var server = new RichEditDocumentServer();
            var document = server.Document;
            document.Unit = DocumentUnit.Point;
            document.BeginUpdate();
            SetUpPage(document, pageBlocks);

            var first = true;
            // Join first: it changes the last paragraph of the page before.
            var starts = pageBlocks.Select((b, i) => i > 0 && !PdfLayout.JoinAcrossPages(pageBlocks[i - 1], b)).ToList();
            for (var i = 0; i < pageBlocks.Count; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                var breakBefore = starts[i];
                var placed = PdfLayout.Place(pageBlocks[i], textArea);
                var floating = placed.OfType<PictureBlock>().Where(p => p.Flow != PictureFlow.Inline).ToList();
                // Floating pictures hang on the first paragraph of their page; a page of only pictures or a table gets one.
                if (floating.Count > 0 && placed.Find(b => b is not PictureBlock { Flow: not PictureFlow.Inline }) is null or TableBlock)
                    placed.Insert(0, Plain(new RectangleF(textArea.Location, SizeF.Empty)));
                foreach (var block in placed.Except(floating))
                {
                    var start = document.Range.End.ToInt() - (first ? 1 : 0); // of the paragraph this block is going to add
                    switch (block)
                    {
                        case ParagraphBlock p: WriteParagraph(document, p, breakBefore, ref first); break;
                        case PictureBlock p: WritePicture(document, p, breakBefore, ref first); break;
                        case TableBlock t: WriteTable(document, t, breakBefore, ref first); break;
                    }
                    breakBefore = false;
                    foreach (var picture in floating) WriteFloating(document, document.Paragraphs.Get(document.CreatePosition(start)).Range.Start, picture);
                    floating = [];
                }
            }
            document.EndUpdate();
            return server.SaveDocument(DocumentFormat.OpenXml);
        }

        RectangleF textArea;

        void SetUpPage(Document document, List<List<Block>> pageBlocks)
        {
            var section = document.Sections[0];
            var size = pages.Count > 0 ? pages[0].Size : new SizeF(595, 842);
            section.Page.Landscape = size.Width > size.Height;
            section.Page.Width = size.Width;
            section.Page.Height = size.Height;

            // Pictures may bleed off the page, so the text decides the margins: the smallest of all pages, because
            // indents and white space can move a block away from the margin but not across it.
            var boxes = pageBlocks.SelectMany(b => b).Where(b => b is not PictureBlock).Select(b => b.Box).ToList();
            float Margin(Func<RectangleF, float> side) => boxes.Count == 0 ? 72 : Math.Clamp(boxes.Min(side), 18, 108);
            var left = Margin(b => b.X);
            // A few points extra: a substitute font may be slightly wider and would wrap the last word of a line.
            var right = Math.Max(12, Margin(b => size.Width - b.Right) - 8);
            var top = Margin(b => b.Y);
            var bottom = Math.Max(18, Margin(b => size.Height - b.Bottom) - 36);
            section.Margins.Left = left;
            section.Margins.Right = right;
            section.Margins.Top = top;
            section.Margins.Bottom = bottom;
            textArea = RectangleF.FromLTRB(left, top, size.Width - right, size.Height - bottom);

            var (header, footer) = running;
            if (header.Count > 0)
            {
                section.Margins.HeaderOffset = Math.Max(12, header.Min(a => a.Box.Y));
                var sub = section.BeginUpdateHeader();
                WriteRunning(sub, header);
                section.EndUpdateHeader(sub);
            }
            if (footer.Count > 0)
            {
                section.Margins.FooterOffset = Math.Max(12, size.Height - footer.Max(a => a.Box.Bottom));
                var sub = section.BeginUpdateFooter();
                WriteRunning(sub, footer);
                section.EndUpdateFooter(sub);
            }
        }

        void WriteRunning(SubDocument sub, List<TextAtom> atoms)
        {
            var first = true;
            foreach (var p in PdfLayout.Place([.. PdfLayout.Paragraphs(atoms)], textArea with { Y = atoms.Min(a => a.Box.Y) }).Cast<ParagraphBlock>())
                WriteParagraph(sub, p, false, ref first);

            foreach (var hit in sub.FindAll(PdfLayout.PageNumber.ToString(), SearchOptions.None).Reverse())
            {
                var at = hit.Start;
                sub.Delete(hit);
                sub.Fields.Create(at, "PAGE");
            }
        }

        static Paragraph NextParagraph(SubDocument document, ref bool first)
        {
            if (!first) document.Paragraphs.Append();
            first = false;
            return document.Paragraphs[^1];
        }

        void WriteParagraph(SubDocument document, ParagraphBlock block, bool breakBefore, ref bool first)
        {
            var paragraph = NextParagraph(document, ref first);
            foreach (var run in block.Runs) Format(document, document.AppendText(run.Text), run.Style);
            Format(document, paragraph.Range, block, breakBefore, keepIndent: true);
        }

        static void Format(SubDocument document, DocumentRange range, TextAtom style)
        {
            var c = document.BeginUpdateCharacters(range);
            c.FontName = style.Font;
            c.FontSize = MathF.Round(style.Size * 2) / 2;
            c.Bold = style.Bold;
            c.Italic = style.Italic;
            c.Underline = style.Underline ? UnderlineType.Single : UnderlineType.None;
            c.Strikeout = style.Strikeout ? StrikeoutType.Single : StrikeoutType.None;
            c.ForeColor = style.Color;
            // Each setter switches the other one off, so the wanted one goes last.
            if (style.Script > 0) { c.Subscript = false; c.Superscript = true; }
            else { c.Superscript = false; c.Subscript = style.Script < 0; }
            document.EndUpdateCharacters(c);
        }

        static void Format(SubDocument document, DocumentRange range, ParagraphBlock block, bool breakBefore, bool keepIndent)
        {
            var p = document.BeginUpdateParagraphs(range);
            p.Alignment = block.Alignment switch
            {
                BlockAlignment.Center => ParagraphAlignment.Center,
                BlockAlignment.Right => ParagraphAlignment.Right,
                BlockAlignment.Justify => ParagraphAlignment.Justify,
                _ => ParagraphAlignment.Left
            };
            // A PDF line that starts left of the text area cannot be reproduced; clamp instead of negative indents.
            var left = keepIndent ? Math.Max(0, block.LeftIndent) : 0;
            p.LeftIndent = left;
            p.RightIndent = keepIndent ? Math.Max(0, block.RightIndent) : 0;
            p.FirstLineIndentType = block.FirstLineIndent > 1 ? ParagraphFirstLineIndent.Indented
                : block.FirstLineIndent < -1 && left > 0 ? ParagraphFirstLineIndent.Hanging : ParagraphFirstLineIndent.None;
            p.FirstLineIndent = Math.Abs(block.FirstLineIndent);
            p.SpacingBefore = Math.Min(block.SpaceBefore, 400);
            p.SpacingAfter = 0;
            p.OutlineLevel = block.HeadingLevel;
            p.PageBreakBefore = breakBefore;
            var natural = block.Runs.Count > 0 ? block.Runs.Max(r => r.Style.LineHeight) : 0;
            var factor = block.LinePitch > 0 && natural > 0 ? MathF.Round(block.LinePitch / natural * 50) / 50 : 1;
            p.LineSpacingType = Math.Abs(factor - 1) < 0.03f ? ParagraphLineSpacing.Single : ParagraphLineSpacing.Multiple;
            if (p.LineSpacingType == ParagraphLineSpacing.Multiple) p.LineSpacingMultiplier = Math.Clamp(factor, 0.8f, 3);
            var tabs = p.BeginUpdateTabs(true);
            tabs.Clear();
            foreach (var stop in block.TabStops) tabs.Add(new TabInfo { Position = stop, Alignment = TabAlignmentType.Left });
            p.EndUpdateTabs(tabs);
            document.EndUpdateParagraphs(p);
        }

        void WritePicture(Document document, PictureBlock block, bool breakBefore, ref bool first)
        {
            var paragraph = NextParagraph(document, ref first);
            var fit = InsertPicture(document, paragraph.Range.Start, block, new SizeF(textArea.Width, textArea.Height * 0.98f));
            var center = Math.Abs(block.Box.X + block.Box.Width / 2 - (textArea.X + textArea.Width / 2)) < 12;
            Format(document, paragraph.Range, new ParagraphBlock(block.Box, [], center ? BlockAlignment.Center : BlockAlignment.Left,
                center ? 0 : Math.Max(0, Math.Min(block.Box.X - textArea.X, textArea.Width - block.Box.Width * fit)), 0, 0, 0, []),
                breakBefore, keepIndent: true);
        }

        static void WriteFloating(Document document, DocumentPosition at, PictureBlock block)
        {
            using var stream = ToPng(block);
            var shape = document.Shapes.InsertPicture(at, DocumentImageSource.FromStream(stream));
            shape.LockAspectRatio = false;
            shape.Size = block.Box.Size;
            shape.TextWrapping = block.Flow == PictureFlow.Behind ? TextWrappingType.BehindText : TextWrappingType.Square;
            shape.RelativeHorizontalPosition = ShapeRelativeHorizontalPosition.Page;
            shape.RelativeVerticalPosition = ShapeRelativeVerticalPosition.Page;
            shape.HorizontalAlignment = ShapeHorizontalAlignment.None;
            shape.VerticalAlignment = ShapeVerticalAlignment.None;
            shape.Offset = block.Box.Location;
        }

        static MemoryStream ToPng(PictureBlock block)
        {
            if (block.Image is byte[] png) return new MemoryStream(png); // cut out of a scan
            var stream = new MemoryStream();
            ((DXImage)block.Image).Save(stream, DXImageFormat.Png);
            stream.Position = 0;
            return stream;
        }

        static float InsertPicture(Document document, DocumentPosition at, PictureBlock block, SizeF room)
        {
            using var stream = ToPng(block);
            var image = document.Images.Insert(at, DocumentImageSource.FromStream(stream));
            var fit = Math.Min(1, Math.Min(room.Width / block.Box.Width, room.Height / block.Box.Height));
            image.Size = new SizeF(block.Box.Width * fit, block.Box.Height * fit);
            return fit;
        }

        static ParagraphBlock Plain(RectangleF box) => new(box, [], BlockAlignment.Left, 0, 0, 0, 0, []);

        void WriteTable(Document document, TableBlock block, bool breakBefore, ref bool first)
        {
            // Without a paragraph in between the word processor joins the two tables.
            if (first && document.Tables.Count > 0) document.Paragraphs.Append();
            var anchor = NextParagraph(document, ref first);
            Format(document, anchor.Range, Plain(block.Box), breakBefore, keepIndent: false);
            int rows = block.Rows.Length - 1, columns = block.Columns.Length - 1;
            var table = document.Tables.Create(document.Range.End, rows, columns, AutoFitBehaviorType.FixedColumnWidth);
            table.BeginUpdate();
            table.TableLayout = TableLayoutType.Fixed;
            if (block.IsLayout)
            {
                table.LeftPadding = 0;
                table.RightPadding = 0;
                foreach (var border in new[] { table.Borders.Left, table.Borders.Right, table.Borders.Top, table.Borders.Bottom,
                             table.Borders.InsideHorizontalBorder, table.Borders.InsideVerticalBorder })
                    border.LineStyle = BorderLineStyle.None;
            }
            for (var c = 0; c < columns; c++)
                for (var r = 0; r < rows; r++)
                {
                    table[r, c].PreferredWidthType = WidthType.Fixed;
                    table[r, c].PreferredWidth = block.Columns[c + 1] - block.Columns[c];
                }
            for (var r = 0; r < rows; r++)
            {
                if (block.IsLayout) break; // its text decides the height
                table.Rows[r].HeightType = HeightType.AtLeast;
                table.Rows[r].Height = block.Rows[r + 1] - block.Rows[r];
            }
            table.EndUpdate();

            foreach (var cell in block.Cells)
                for (var i = 0; i < cell.Content.Count; i++)
                {
                    DocumentRange Content() => table[cell.Row, cell.Column].ContentRange;
                    if (i > 0) document.Paragraphs.Insert(Content().End);
                    if (cell.Content[i] is PictureBlock picture)
                    {
                        var width = block.Columns[cell.Column + cell.ColumnSpan] - block.Columns[cell.Column] - 12;
                        InsertPicture(document, Content().End, picture, new SizeF(width, textArea.Height));
                        Format(document, document.Paragraphs.Get(Content())[^1].Range, Plain(picture.Box), false, keepIndent: false);
                    }
                    else if (cell.Content[i] is ParagraphBlock text)
                    {
                        foreach (var run in text.Runs) Format(document, document.InsertText(Content().End, run.Text), run.Style);
                        Format(document, document.Paragraphs.Get(Content())[^1].Range, text, false, keepIndent: block.IsLayout);
                    }
                }

            // Right to left, so that a merge never shifts the column index of a cell that still has to be merged.
            foreach (var cell in block.Cells.Where(c => c.ColumnSpan > 1 || c.RowSpan > 1)
                         .OrderByDescending(c => c.Column).ThenByDescending(c => c.Row))
                table.MergeCells(table[cell.Row, cell.Column], table[cell.Row + cell.RowSpan - 1, cell.Column + cell.ColumnSpan - 1]);
            // The paragraph after the table is where the next block goes.
            first = true;
        }
    }

    /// <summary>PDF font names (SegoeUI, ArialMT, TimesNewRomanPSMT) mapped to fonts this computer has.</summary>
    static class Fonts
    {
        static readonly Dictionary<string, string> Installed = Load();

        static Dictionary<string, string> Load()
        {
            using var fonts = new InstalledFontCollection();
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var family in fonts.Families) map[Key(family.Name)] = family.Name;
            return map;
        }

        static string Key(string name) => new(name.Where(char.IsLetterOrDigit).ToArray());

        public static string Resolve(string? family, string? baseFont)
        {
            foreach (var name in new[] { family, baseFont?.Split('+')[^1] })
            {
                if (string.IsNullOrEmpty(name)) continue;
                if (Installed.TryGetValue(Key(name), out var hit)) return hit;
                var plain = name.Split(',', '-')[0];
                foreach (var suffix in new[] { "", "PSMT", "MT", "PS", "Std", "Pro" })
                    if (plain.EndsWith(suffix, StringComparison.Ordinal)
                        && Installed.TryGetValue(Key(plain[..^suffix.Length]), out hit)) return hit;
            }
            var all = family + baseFont;
            bool Has(params string[] parts) => parts.Any(p => all.Contains(p, StringComparison.OrdinalIgnoreCase));
            return Has("mono", "cour", "consol", "typewriter") ? "Courier New"
                : Has("times", "serif", "roman", "garamond", "georgia", "minion", "cmr", "book") && !Has("sans", "helvetica") ? "Times New Roman"
                : "Arial";
        }
    }
}
