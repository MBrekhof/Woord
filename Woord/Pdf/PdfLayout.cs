using System.Text;
using System.Text.RegularExpressions;

namespace Woord.Pdf;

/// <summary>A piece of text as the PDF draws it. Coordinates are points, origin top-left (y grows downwards).</summary>
public sealed record TextAtom(string Text, RectangleF Box, float Baseline, string Font, float Size,
    bool Bold, bool Italic, bool Underline, bool Strikeout, Color Color, float LineHeight = 0, int Script = 0)
{
    /// <summary>Text recognition was far from sure: it may be a drawing, such as a signature.</summary>
    public bool Doubtful { get; init; }
}

public sealed record RuleLine(float X1, float Y1, float X2, float Y2)
{
    public bool Horizontal => Math.Abs(Y1 - Y2) <= Math.Abs(X1 - X2);
}

public sealed record PictureAtom(RectangleF Box, object Image);

public sealed record TextRun(string Text, TextAtom Style);

public abstract record Block(RectangleF Box);

public enum BlockAlignment { Left, Center, Right, Justify }

public sealed record ParagraphBlock(RectangleF Box, List<TextRun> Runs, BlockAlignment Alignment,
    float LeftIndent, float FirstLineIndent, float SpaceBefore, float LinePitch, List<float> TabStops) : Block(Box)
{
    public int HeadingLevel { get; set; }
    public float RightIndent { get; init; }
    /// <summary>The left and right edge of the region the indents are relative to; null in a column that is flattened.</summary>
    public (float Left, float Right)? Region { get; init; }
    public string Text => string.Concat(Runs.Select(r => r.Text));
    public float MaxSize => Runs.Max(r => r.Style.Size);
}

public sealed record TableCell(int Row, int Column, int ColumnSpan, int RowSpan, List<Block> Content);

public sealed record TableBlock(RectangleF Box, float[] Columns, float[] Rows, List<TableCell> Cells) : Block(Box)
{
    /// <summary>True for text blocks that merely stand side by side: a table without borders keeps them there.</summary>
    public bool IsLayout { get; init; }
}

public enum PictureFlow { Inline, Beside, Behind }

public sealed record PictureBlock(RectangleF Box, object Image, PictureFlow Flow = PictureFlow.Inline) : Block(Box);

/// <summary>Everything the reader found on one page.</summary>
public sealed class PageContent
{
    public required SizeF Size { get; init; }
    public List<TextAtom> Text { get; init; } = [];
    public List<RuleLine> Rules { get; init; } = [];
    public List<PictureAtom> Pictures { get; init; } = [];
    /// <summary>Something is drawn that is neither text nor a picture; it matters when the page has nothing else.</summary>
    public bool HasUnreadable { get; set; }
    /// <summary>Text that cannot be seen: the text layer that a scanner puts on or behind the picture of the page.</summary>
    public int HiddenCharacters { get; set; }
    public int Characters { get; private set; }

    public void Add(TextAtom atom)
    {
        Text.Add(atom);
        Characters += Count(atom.Text);
    }

    public static int Count(string text) => text.Count(c => !char.IsWhiteSpace(c) && !char.IsControl(c));
}

/// <summary>
/// Rebuilds reading order, paragraphs and tables from positioned text. A PDF stores none of these, so everything here
/// is a heuristic; there is no DevExpress type in this file, which keeps it testable.
/// </summary>
public static partial class PdfLayout
{
    sealed class Line
    {
        public List<TextAtom> Atoms = [];
        public RectangleF Box;
        public float Baseline;
        public float Size;
        public float Right => Box.Right;
        public void Add(TextAtom atom)
        {
            Atoms.Add(atom);
            Box = RectangleF.Union(Box, atom.Box);
            Size = Math.Max(Size, atom.Size);
        }
    }

    public static List<Block> Analyze(PageContent page)
    {
        var atoms = page.Text.Where(a => a.Text.Length > 0).ToList();
        var blocks = new List<Block>();

        foreach (var table in FindTables(page.Rules, atoms, out var used))
        {
            blocks.Add(table);
            atoms.RemoveAll(used.Contains);
        }

        // A picture with something beside or on top of it keeps its place on the page; the others stand in the text.
        var lines = BuildLines(atoms);
        var boxes = lines.Select(l => l.Box).Concat(blocks.Select(b => b.Box)).ToList();
        var floating = new List<Block>();
        // Letterheads and logos outside the block of text would push the text around when they stood in it.
        var (first, last) = lines.Count == 0 ? (float.MinValue, float.MaxValue) : (lines.Min(l => l.Box.Y), lines.Max(l => l.Box.Bottom));
        foreach (var p in page.Pictures)
        {
            bool SameHeight(RectangleF o) => Math.Min(o.Bottom, p.Box.Bottom) - Math.Max(o.Y, p.Box.Y) > Math.Min(o.Height, p.Box.Height) * 0.4f;
            var beside = boxes.Concat(page.Pictures.Where(o => o != p).Select(o => o.Box)).Where(SameHeight).ToList();
            var flow = boxes.Any(o => SameHeight(o) && Math.Min(o.Right, p.Box.Right) - Math.Max(o.X, p.Box.X) > o.Width * 0.5f) ? PictureFlow.Behind
                : beside.Count > 0 || p.Box.Bottom <= first || p.Box.Y >= last ? PictureFlow.Beside : PictureFlow.Inline;
            (flow == PictureFlow.Inline ? blocks : floating).Add(new PictureBlock(p.Box, p.Image, flow));
        }
        return [.. floating, .. Order(lines, blocks)];
    }

    /// <summary>
    /// Makes positions relative to the area the blocks end up in: indents from its sides, and white space above a
    /// paragraph from the block before it, whatever kind of block that is.
    /// </summary>
    public static List<Block> Place(List<Block> blocks, RectangleF area)
    {
        var top = area.Y;
        var result = new List<Block>();
        foreach (var block in blocks)
        {
            switch (block)
            {
                case ParagraphBlock p:
                    p = p with { SpaceBefore = Math.Max(0, p.Box.Y - top) };
                    if (p.Region is var (left, right))
                    {
                        var shift = Snap(left - area.X);
                        var rest = area.Right - right;
                        p = p with
                        {
                            LeftIndent = p.LeftIndent + shift,
                            TabStops = p.TabStops.Select(t => t + shift).ToList(),
                            // Left-aligned text may use the full width; the other alignments need both edges.
                            RightIndent = p.Alignment == BlockAlignment.Left || p.RightIndent + rest < 12 ? 0 : p.RightIndent + rest
                        };
                    }
                    result.Add(p);
                    break;
                case TableBlock { IsLayout: true } t:
                    var columns = t.Columns.ToArray();
                    columns[0] = Math.Min(columns[0], area.X);
                    columns[^1] = Math.Max(columns[^1], area.Right);
                    result.Add(t with
                    {
                        Columns = columns,
                        Cells = t.Cells.Select(c => c with
                        {
                            Content = Place(c.Content, RectangleF.FromLTRB(columns[c.Column], t.Box.Y, columns[c.Column + 1] - 4, t.Box.Bottom))
                        }).ToList()
                    });
                    break;
                default:
                    result.Add(block);
                    if (block is PictureBlock { Flow: not PictureFlow.Inline }) continue; // takes no room in the text
                    break;
            }
            top = block.Box.Bottom;
        }
        return result;
    }

    // ---------------------------------------------------------------- lines

    static List<Line> BuildLines(IEnumerable<TextAtom> atoms)
    {
        var lines = new List<Line>();
        foreach (var atom in AttachScripts(atoms.Where(a => !string.IsNullOrWhiteSpace(Clean(a.Text))).ToList()).OrderBy(a => a.Baseline))
        {
            // The tolerance follows the smaller font: a large title must not swallow the small lines beside it.
            var line = lines.LastOrDefault(l => Math.Abs(l.Baseline - atom.Baseline) <= Math.Min(l.Size, atom.Size) * 0.2f);
            if (line == null) lines.Add(line = new Line { Baseline = atom.Baseline, Box = atom.Box, Size = atom.Size });
            line.Add(atom);
        }
        foreach (var l in lines) l.Atoms.Sort((a, b) => a.Box.X.CompareTo(b.Box.X));
        return lines.SelectMany(SplitAtGaps).ToList();
    }

    /// <summary>Superscripts and subscripts sit off the baseline; move them onto the baseline of the word they touch.</summary>
    static List<TextAtom> AttachScripts(List<TextAtom> atoms)
    {
        for (var i = 0; i < atoms.Count; i++)
        {
            var a = atoms[i];
            // The word may stand on either side: a footnote starts with its number.
            var host = atoms.FirstOrDefault(h => h.Script == 0 && a.Size < h.Size * 0.85f
                && a.Baseline > h.Baseline - h.Size * 0.65f && a.Baseline < h.Baseline + h.Size * 0.3f
                && Math.Abs(a.Baseline - h.Baseline) > h.Size * 0.05f
                && (Math.Abs(a.Box.X - h.Box.Right) < h.Size * 0.3f || a.Text.Trim().Length < 4 && Math.Abs(h.Box.X - a.Box.Right) < h.Size * 0.4f));
            if (host != null)
                atoms[i] = a with { Script = a.Baseline < host.Baseline ? 1 : -1, Baseline = host.Baseline, Size = host.Size, Box = a.Box with { Y = host.Box.Y, Height = host.Box.Height } };
        }
        return atoms;
    }

    /// <summary>A wide gap inside a line separates columns or tab positions; keep the parts apart for now.</summary>
    static IEnumerable<Line> SplitAtGaps(Line line)
    {
        var gaps = line.Atoms.Pairwise((a, b) => b.Box.X - a.Box.Right).Where(g => g > line.Size * 0.1f).Order().ToList();
        // Justified text in a narrow column has wide gaps too, but they are all equally wide.
        var usual = gaps.Count >= 3 && gaps[gaps.Count / 2] < line.Size * 3.5f ? gaps[gaps.Count / 2] * 1.8f : 0;
        var limit = Math.Max(usual, Math.Max(line.Size * 1.1f, 9f));

        Line? current = null;
        foreach (var atom in line.Atoms)
        {
            // A bullet belongs to the text behind it, however wide the gap.
            var bullet = current is { Atoms: [{ Text: var only }] } && only.Trim().Length <= 3 && ListMarker().IsMatch(only + " ") && atom.Box.X - current.Right < Math.Max(line.Size * 3, char.IsLetter(atom.Text.TrimStart().FirstOrDefault()) ? 40 : 0); // half an inch is a common indent, but a dash can also be an empty amount
            if (current == null || atom.Box.X - current.Right > limit && !bullet)
            {
                if (current != null) yield return current;
                current = new Line { Baseline = atom.Baseline, Box = atom.Box, Size = atom.Size };
            }
            current.Add(atom);
        }
        if (current != null) yield return current;
    }

    // ---------------------------------------------------------------- reading order

    static List<Block> Order(List<Line> lines, List<Block> boxes, bool inColumn = false)
    {
        if (lines.Count == 0) return [.. boxes.OrderBy(b => b.Box.Y)];

        // Columns inside a column come out as rows with tabs, there are no nested tables.
        if (FindGutter(lines) is var (gutter, prose) && (prose || !inColumn))
        {
            // Boxes that cross the gutter would be cut in half, so they first split the region vertically.
            var crossing = boxes.Where(b => b.Box.X < gutter - 5 && b.Box.Right > gutter + 5).OrderBy(b => b.Box.Y).FirstOrDefault();
            if (crossing != null) return SplitAt(lines, boxes, crossing, inColumn);
            // A line below (or above) columns that hangs clear of them does not belong to the column it happens to start in.
            if (!prose && OneSidedCut(lines, gutter) is { } cut) return SplitAtHeight(lines, boxes, cut, inColumn);
            var columns = Columns(lines, boxes, gutter).Select(c => (c.X, Blocks: Order(c.Lines, c.Boxes, inColumn: true))).ToList();
            // Newspaper columns read one after the other; unrelated blocks side by side stay side by side.
            if (prose) return columns.SelectMany(c => c.Blocks).Select(b => b is ParagraphBlock p ? p with { Region = null } : b).ToList();
            return columns.Any(c => c.Blocks.Any(b => b is TableBlock)) ? columns.SelectMany(c => c.Blocks).ToList() : [LayoutTable(columns)];
        }

        // Full-width text above or below columns hides the gutter: take the largest run of lines that has one apart.
        var rows = lines.OrderBy(l => Middle(l.Box)).ToList();
        foreach (var (start, size) in inColumn ? [] : Runs(rows))
        {
            if (start > 0 && Middle(rows[start].Box) - Middle(rows[start - 1].Box) < 1
                || start + size < rows.Count && Middle(rows[start + size].Box) - Middle(rows[start + size - 1].Box) < 1) continue; // cuts through a row
            if (FindGutter(rows.GetRange(start, size)) == null) continue;
            var at = start > 0 ? start : size;
            return SplitAtHeight(lines, boxes, (Middle(rows[at - 1].Box) + Middle(rows[at].Box)) / 2, inColumn);
        }

        var paragraphs = BuildParagraphs(lines, boxes);
        return [.. paragraphs.Concat(boxes).OrderBy(b => b.Box.Y)];
    }

    /// <summary>Runs of lines that may have columns, longest first. On a full page only those between lines that cross a left edge.</summary>
    static IEnumerable<(int Start, int Size)> Runs(List<Line> rows)
    {
        if (rows.Count <= 120)
            return from size in Enumerable.Range(4, Math.Max(0, rows.Count - 4)).Reverse()
                   from start in Enumerable.Range(0, rows.Count - size + 1)
                   select (start, size);
        var runs = new HashSet<(int Start, int Size)>();
        foreach (var x in rows.Select(l => l.Box.X).Distinct())
            for (int i = 0, start = 0; i <= rows.Count; i++)
            {
                if (i < rows.Count && !(rows[i].Box.X < x && rows[i].Right >= x - 8)) continue; // as FindGutter sees it
                if (i - start >= 4 && i - start < rows.Count) runs.Add((start, i - start));
                start = i + 1;
            }
        return runs.OrderByDescending(r => r.Size).ThenBy(r => r.Start);
    }

    static List<Block> SplitAtHeight(List<Line> lines, List<Block> boxes, float y, bool inColumn) =>
    [
        .. Order(lines.Where(l => Middle(l.Box) < y).ToList(), boxes.Where(b => Middle(b.Box) < y).ToList(), inColumn),
        .. Order(lines.Where(l => Middle(l.Box) >= y).ToList(), boxes.Where(b => Middle(b.Box) >= y).ToList(), inColumn)
    ];

    static float? OneSidedCut(List<Line> lines, float gutter)
    {
        var rows = lines.OrderBy(l => l.Box.Y).ToList();
        var bottom = rows[0].Box.Bottom;
        for (var i = 1; i < rows.Count; i++)
        {
            bool OneSided(IEnumerable<Line> part) => part.Select(l => l.Box.X < gutter).Distinct().Count() == 1;
            if (rows[i].Box.Y - bottom > rows[i].Box.Height * 1.8f && (OneSided(rows.Take(i)) || OneSided(rows.Skip(i))))
                return (bottom + rows[i].Box.Y) / 2;
            bottom = Math.Max(bottom, rows[i].Box.Bottom);
        }
        return null;
    }

    static List<(float X, List<Line> Lines, List<Block> Boxes)> Columns(List<Line> lines, List<Block> boxes, float gutter)
    {
        var result = new List<(float X, List<Line> Lines, List<Block> Boxes)>();
        foreach (var right in new[] { false, true })
        {
            var part = lines.Where(l => l.Box.X >= gutter == right).ToList();
            var partBoxes = boxes.Where(b => b.Box.X >= gutter == right).ToList();
            if (FindGutter(part) is var (inner, _) && !partBoxes.Any(b => b.Box.X < inner && b.Box.Right > inner))
                result.AddRange(Columns(part, partBoxes, inner));
            else result.Add((Math.Min(part.Min(l => l.Box.X), partBoxes.Select(b => b.Box.X).DefaultIfEmpty(float.MaxValue).Min()), part, partBoxes));
        }
        return result;
    }

    static TableBlock LayoutTable(List<(float X, List<Block> Blocks)> columns)
    {
        var box = columns.SelectMany(c => c.Blocks).Select(b => b.Box).Aggregate(RectangleF.Union);
        var edges = columns.Select(c => c.X).Append(box.Right + 12).ToArray();
        return new TableBlock(box, edges, [box.Y, box.Bottom],
            columns.Select((c, i) => new TableCell(0, i, 1, 1, c.Blocks)).ToList()) { IsLayout = true };
    }

    static List<Block> SplitAt(List<Line> lines, List<Block> boxes, Block at, bool inColumn)
    {
        var y = Middle(at.Box);
        return [
            .. Order(lines.Where(l => Middle(l.Box) < y).ToList(), boxes.Where(b => b != at && Middle(b.Box) < y).ToList(), inColumn),
            at,
            .. Order(lines.Where(l => Middle(l.Box) >= y).ToList(), boxes.Where(b => b != at && Middle(b.Box) >= y).ToList(), inColumn)];
    }

    static float Middle(RectangleF r) => r.Y + r.Height / 2;

    /// <summary>
    /// The x of a vertical white strip that separates columns. Tables have such strips too, so either both sides are
    /// running text, or the sides do not share baselines (cells of one row do, unrelated columns do not).
    /// </summary>
    static (float X, bool Prose)? FindGutter(List<Line> lines)
    {
        if (lines.Count < 4) return null;
        var sorted = lines.OrderBy(l => l.Box.X).ToList();
        var gutters = new List<float>();
        var columns = new List<List<Line>> { new() };
        var reach = sorted[0].Right;
        foreach (var line in sorted)
        {
            if (line.Box.X - reach > 8)
            {
                gutters.Add((line.Box.X + reach) / 2);
                columns.Add([]);
            }
            columns[^1].Add(line);
            reach = Math.Max(reach, line.Right);
        }
        var prose = columns.Select(IsProse).ToList();
        for (var i = 0; i < gutters.Count; i++)
        {
            var a = columns.Take(i + 1).SelectMany(c => c).ToList();
            var b = columns.Skip(i + 1).SelectMany(c => c).ToList();
            if ((IsProse(a) || prose.Take(i + 1).All(p => p)) && (IsProse(b) || prose.Skip(i + 1).All(p => p))) return (gutters[i], true);
            if (Independent(a, b)) return (gutters[i], false);
            if (i + 1 == gutters.Count && prose.Take(i + 1).All(p => p) && IsShortColumn(columns[i], b)) return (gutters[i], true);
        }
        return null;
    }

    /// <summary>
    /// The last column of an article may stop after a few lines, which run level with those of the column before it. That
    /// one has to be wrapped text: an address or the cells of a table are shorter, and start with a capital every time.
    /// </summary>
    static bool IsShortColumn(List<Line> full, List<Line> last) =>
        last.Count < 4 && last.Average(l => l.Atoms.Sum(a => a.Text.Length)) > 18
        && full.Count >= 6 && full.Count(l => char.IsUpper(LineText(l).TrimStart().FirstOrDefault())) <= full.Count / 2
        && full.OrderBy(l => l.Baseline).Zip(last.OrderBy(l => l.Baseline)).All(p => Math.Abs(p.First.Baseline - p.Second.Baseline) < 2);

    static bool Independent(List<Line> a, List<Line> b)
    {
        var (few, many) = a.Count <= b.Count ? (a, b) : (b, a);
        if (few.Count < 2) return false;
        // Only a real side-by-side counts, not two blocks at different heights.
        var overlap = Math.Min(few.Max(l => l.Box.Bottom), many.Max(l => l.Box.Bottom)) - Math.Max(few.Min(l => l.Box.Y), many.Min(l => l.Box.Y));
        if (overlap <= 0) return false;
        // Cells of a table seldom are bulleted lists.
        if (a.Count(IsListItem) >= 2 && b.Count(IsListItem) >= 2) return true;
        var shared = few.Count(f => many.Any(m => Math.Abs(m.Baseline - f.Baseline) < 1));
        return shared <= few.Count * 0.34f;
    }

    static bool IsListItem(Line line)
    {
        var text = LineText(line);
        return ListMarker().Match(text) is { Success: true } mark && !string.IsNullOrWhiteSpace(text[mark.Length..]);
    }

    static bool IsProse(List<Line> lines)
    {
        if (lines.Count < 4) return false;
        var width = lines.Max(l => l.Right) - lines.Min(l => l.Box.X);
        var widths = lines.Select(l => l.Box.Width).Order().ToList();
        var characters = lines.Average(l => l.Atoms.Sum(a => a.Text.Length));
        return widths[widths.Count / 2] > width * 0.6f && characters > 18;
    }

    // ---------------------------------------------------------------- paragraphs

    static List<ParagraphBlock> BuildParagraphs(List<Line> lines, List<Block>? boxes = null)
    {
        var result = new List<ParagraphBlock>();
        if (lines.Count == 0) return result;
        var left = lines.Min(l => l.Box.X);
        var right = lines.Max(l => l.Right);

        // Lines that share a baseline are one row with tabs between the parts.
        var rows = new List<List<Line>>();
        foreach (var line in lines.OrderBy(l => l.Baseline))
        {
            if (rows.Count > 0 && line.Baseline - rows[^1][0].Baseline <= Math.Min(line.Size, rows[^1][0].Size) * 0.2f) rows[^1].Add(line);
            else rows.Add([line]);
        }
        foreach (var row in rows) row.Sort((a, b) => a.Box.X.CompareTo(b.Box.X));
        var pitches = rows.Pairwise((a, b) => b[0].Baseline - a[0].Baseline).Where(p => p > 0).Order().ToList();
        // On a page with a few lines the usual distance may be white space; no text is set wider than this.
        var widest = rows.Max(r => r[0].Size) * 2.5f;
        var pitch = pitches.Count == 0 ? rows[0][0].Size * 1.2f : Math.Min(widest, pitches[pitches.Count / 4]);

        var group = new List<Line>();
        var previousBottom = float.NaN;
        void Flush()
        {
            if (group.Count == 0) return;
            result.Add(MakeParagraph(group, left, right, previousBottom));
            previousBottom = group[^1].Box.Bottom;
            group = [];
        }

        var edges = BlockEdges(rows, pitch, right);
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (row.Count > 1)
            {
                Flush();
                result.Add(MakeTabbedRow(row, left, previousBottom) with { Region = (left, right) });
                previousBottom = row.Max(l => l.Box.Bottom);
                continue;
            }
            if (group.Count > 0 && (StartsNewParagraph(group, row[0], pitch, edges[i]) || Between(boxes, group[^1], row[0]))) Flush();
            group.Add(row[0]);
        }
        Flush();
        return result;
    }

    /// <summary>
    /// The right edge the author's text wrapped at, per row. Usually that of the region, but an indented block (an
    /// abstract, a quotation) wraps earlier; it shows as rows with one left edge that mostly end near one right edge.
    /// </summary>
    static float[] BlockEdges(List<List<Line>> rows, float pitch, float right)
    {
        var edges = Enumerable.Repeat(right, rows.Count).ToArray();
        for (var start = 0; start < rows.Count;)
        {
            var end = start + 1;
            while (end < rows.Count && rows[start].Count == 1 && rows[end].Count == 1
                   && Math.Abs(rows[end][0].Box.X - rows[start][0].Box.X) < 2
                   && Math.Abs(rows[end][0].Size - rows[start][0].Size) < rows[start][0].Size * 0.1f
                   && rows[end][0].Baseline - rows[end - 1][0].Baseline < pitch * 1.4f) end++;
            var block = rows[start..end].Select(r => r[0]).ToList();
            var edge = block.Max(l => l.Right);
            // The last line does not count: it may end anywhere.
            var full = block.SkipLast(1).Count(l => edge - l.Right < Math.Min(block[0].Size * 4, block.Max(x => x.Box.Width) * 0.25f));
            if (block.Count >= 4 && full >= (block.Count - 1) * 0.6) Array.Fill(edges, edge, start, end - start);
            // Lines of very different lengths did not wrap: an address, a list of names.
            else if (block.Count >= 3 && full <= (block.Count - 1) * 0.4) Array.Fill(edges, float.MaxValue, start, end - start);
            start = end;
        }
        return edges;
    }

    static bool Between(List<Block>? boxes, Line a, Line b) =>
        boxes != null && boxes.Any(x => Middle(x.Box) > a.Baseline && Middle(x.Box) < b.Baseline);

    static bool StartsNewParagraph(List<Line> group, Line next, float pitch, float right)
    {
        var last = group[^1];
        var gap = next.Baseline - last.Baseline;
        var expected = Math.Max(pitch, Math.Max(last.Size, next.Size) * 1.15f);
        if (group.Count > 1) expected = Math.Min(expected * 1.1f, (last.Baseline - group[0].Baseline) / (group.Count - 1));
        if (gap > expected * 1.3f) return true;
        if (Math.Abs(last.Size - next.Size) > last.Size * 0.1f) return true;
        if (last.Atoms.All(a => a.Bold) != next.Atoms.All(a => a.Bold) && group.All(l => l.Atoms.All(a => a.Bold))) return true;
        if (ListMarker().IsMatch(LineText(next)) || Leader().IsMatch(LineText(last))) return true;

        // The next word would still have fitted on the previous line, so the author ended the paragraph there.
        var centered = Math.Abs((last.Box.X + last.Right) - (next.Box.X + next.Right)) < 6 && Math.Abs(last.Box.X - next.Box.X) > 3;
        var firstWord = next.Atoms[0].Box.Width * FirstWordShare(next.Atoms[0].Text);
        // Centred lines have no common edge; the widest one shows how much fits.
        if (centered ? last.Box.Width + firstWord + last.Size * 0.6f < Math.Max(next.Box.Width, group.Max(l => l.Box.Width))
                : last.Right + firstWord + last.Size * 0.6f < right) return true;

        // First-line indent.
        return next.Box.X > last.Box.X + next.Size * 0.9f && !(group.Count == 1 && ListMarker().IsMatch(LineText(last)));
    }

    static float FirstWordShare(string text)
    {
        var space = text.TrimStart().IndexOf(' ');
        return space <= 0 ? 1 : (float)space / text.Length;
    }

    static ParagraphBlock MakeParagraph(List<Line> lines, float left, float right, float previousBottom)
    {
        var box = lines.Select(l => l.Box).Aggregate(RectangleF.Union);
        var builder = new RunBuilder();
        for (var i = 0; i < lines.Count; i++)
        {
            if (i > 0) builder.JoinLine(lines[i].Atoms[0]);
            foreach (var atom in lines[i].Atoms) builder.Add(atom);
        }
        builder.Trim();

        var alignment = GuessAlignment(lines, left, right);
        var bodyLeft = lines.Count > 1 ? lines.Skip(1).Min(l => l.Box.X) : lines[0].Box.X;
        var first = lines[0].Box.X - bodyLeft;
        var aligned = alignment is BlockAlignment.Left or BlockAlignment.Justify;
        return new ParagraphBlock(box, builder.Runs, alignment,
            aligned ? Snap(bodyLeft - left) : 0, aligned ? Snap(first) : 0,
            float.IsNaN(previousBottom) ? 0 : Math.Max(0, lines[0].Box.Y - previousBottom),
            lines.Count > 1 ? (lines[^1].Baseline - lines[0].Baseline) / (lines.Count - 1) : 0, [])
        { RightIndent = alignment == BlockAlignment.Justify ? Snap(right - box.Right) : 0, Region = (left, right) };
    }

    static ParagraphBlock MakeTabbedRow(List<Line> parts, float left, float previousBottom)
    {
        var builder = new RunBuilder();
        for (var i = 0; i < parts.Count; i++)
        {
            if (i > 0) builder.Tab();
            foreach (var atom in parts[i].Atoms) builder.Add(atom);
        }
        builder.Trim();
        var box = parts.Select(l => l.Box).Aggregate(RectangleF.Union);
        return new ParagraphBlock(box, builder.Runs, BlockAlignment.Left, Snap(parts[0].Box.X - left), 0,
            float.IsNaN(previousBottom) ? 0 : Math.Max(0, box.Y - previousBottom), 0,
            parts.Skip(1).Select(p => p.Box.X - left).ToList());
    }

    static float Snap(float value) => Math.Abs(value) < 2 ? 0 : value;

    static BlockAlignment GuessAlignment(List<Line> lines, float left, float right)
    {
        var width = right - left;
        bool All(Func<Line, bool> test) => lines.All(test);
        var edge = lines.Max(l => l.Right);
        var sameStart = lines.Skip(1).All(l => Math.Abs(l.Box.X - lines[^1].Box.X) < 1.5f);
        if (lines.Count > 2 && sameStart && lines.SkipLast(1).All(l => edge - l.Right < 1.5f)) return BlockAlignment.Justify;
        if ((lines.Count == 1 || !sameStart || Math.Abs(lines[0].Box.X - lines[1].Box.X) > 1.5f)
            && All(l => l.Box.X - left > width * 0.04f && Math.Abs((l.Box.X - left) - (right - l.Right)) < width * 0.03f))
            return BlockAlignment.Center;
        if (All(l => l.Box.X - left > width * 0.15f && right - l.Right < 3)) return BlockAlignment.Right;
        return BlockAlignment.Left;
    }

    static string LineText(Line line) => string.Concat(line.Atoms.Select(a => a.Text));

    [GeneratedRegex(@"^\s*([\u2022\u25CF\u25AA\u25E6\uF0B7\uF0A7\u2023]|[-\u2013]\s|\(?\d{1,3}[.)]\s|\(?[a-zA-Z][.)]\s)")]
    private static partial Regex ListMarker();

    /// <summary>The end of a line in a table of contents: dots and a page number.</summary>
    [GeneratedRegex(@"(\.\s?){4,}\s*[\divxlc]+\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex Leader();

    /// <summary>Joins atoms into runs of equal formatting and puts back the spaces a PDF usually leaves out.</summary>
    sealed class RunBuilder
    {
        readonly List<(StringBuilder Text, TextAtom Style)> runs = [];
        TextAtom? last;

        public List<TextRun> Runs => runs.Where(r => r.Text.Length > 0).Select(r => new TextRun(r.Text.ToString(), r.Style)).ToList();

        StringBuilder? Current => runs.Count > 0 && runs[^1].Text.Length > 0 ? runs[^1].Text : null;

        public void Add(TextAtom atom)
        {
            var value = Clean(atom.Text);
            if (value.Length == 0) return;
            if (last != null && atom.Box.X - last.Box.Right > atom.Size * (Ligature(last.Text) && char.IsLower(value[0]) ? 1 : 0.14f) && !value.StartsWith(' ')) Space();
            if (runs.Count == 0 || !SameStyle(runs[^1].Style, atom)) runs.Add((new StringBuilder(value), atom));
            else runs[^1].Text.Append(value);
            last = atom;
        }

        public void JoinLine(TextAtom next)
        {
            last = null;
            Trim();
            if (Current is { Length: > 2 } text && text[^1] is '-' or '\u00AD'
                && (Current![^1] == '\u00AD' || char.IsLower(Current[^2]) && char.IsLower(next.Text.TrimStart().FirstOrDefault())
                    && !CompoundStart().IsMatch(Current.ToString())))
                Current.Length--;
            else if (Current is { } t && t[^1] != '-') Space();
        }

        public void Tab()
        {
            last = null;
            Trim();
            Current?.Append('\t');
        }

        public void Trim()
        {
            while (Current is { } text && text[^1] == ' ') text.Length--;
        }

        void Space()
        {
            if (Current is { } text && !char.IsWhiteSpace(text[^1])) text.Append(' ');
        }

        static bool SameStyle(TextAtom a, TextAtom b) =>
            a.Font == b.Font && Math.Abs(a.Size - b.Size) < 0.25f && a.Bold == b.Bold && a.Italic == b.Italic
            && a.Underline == b.Underline && a.Strikeout == b.Strikeout && a.Script == b.Script && a.Color.ToArgb() == b.Color.ToArgb();
    }

    /// <summary>Words that keep their hyphen when a line happens to end there (well-known, self-service).</summary>
    [GeneratedRegex(@"\b(well|self|high|low|long|short|non|ex|half|cross|real|full|hard|up|end)-$", RegexOptions.IgnoreCase)]
    private static partial Regex CompoundStart();

    static bool Ligature(string text) => text[^1] is >= '\uFB00' and <= '\uFB06' || text.EndsWith("fi") || text.EndsWith("fl");

    /// <summary>Ligature glyphs become letters and symbol-font bullets become real bullets, so search and spelling work.</summary>
    internal static string Clean(string text)
    {
        // Some fonts have a ligature that is too narrow, which producers repair with a space: "certi\uFB01 ed".
        text = SplitLigature().Replace(text, "");
        if (!text.Any(c => c is >= '\uFB00' and <= '\uFB06' or >= '\uF000' and <= '\uF0FF' or '\u00A0' or < ' ')) return text;
        var sb = new StringBuilder(text.Length);
        foreach (var c in text)
            sb.Append(c switch
            {
                >= '\uFB00' and <= '\uFB06' => c.ToString().Normalize(NormalizationForm.FormKC),
                '\uF0B7' or '\uF0A7' or '\uF0D8' or '\uF076' => "\u2022",
                '\u00A0' => " ",
                < ' ' => "",
                _ => c.ToString()
            });
        return sb.ToString();
    }

    // Not \uFB00 (ff): words do end in that one.
    [GeneratedRegex(@"(?<=[\uFB01-\uFB04]) (?=\p{Ll})")]
    private static partial Regex SplitLigature();

    // ---------------------------------------------------------------- tables

    /// <summary>Finds grids drawn with ruling lines. Tables without lines come out as rows with tabs.</summary>
    static List<TableBlock> FindTables(List<RuleLine> rules, List<TextAtom> atoms, out HashSet<TextAtom> used)
    {
        used = [];
        var tables = new List<TableBlock>();
        if (rules.Count > 10_000) return tables; // a map or a technical drawing; Connected is quadratic
        // Smallest first: a table inside a cell takes its text before the outer table can.
        foreach (var component in Connected(rules).OrderBy(Area))
        {
            var vertical = component.Where(r => !r.Horizontal).ToList();
            var horizontal = component.Where(r => r.Horizontal).ToList();
            var xs = Cluster(vertical.Select(r => (r.X1 + r.X2) / 2));
            var ys = Cluster(horizontal.Select(r => (r.Y1 + r.Y2) / 2));
            if (xs.Length < 3 || ys.Length < 2 || xs.Length * ys.Length > 5000) continue;

            var box = RectangleF.FromLTRB(xs[0], ys[0], xs[^1], ys[^1]);
            var mine = used;
            var inside = atoms.Where(a => !mine.Contains(a) && box.Contains(a.Box.X + a.Box.Width / 2, Middle(a.Box))).ToList();
            if (inside.Count == 0) continue;

            bool Wall(float x, float top, float bottom) =>
                vertical.Any(r => Math.Abs((r.X1 + r.X2) / 2 - x) < 2.5f && Covers(r.Y1, r.Y2, top, bottom));
            bool Floor(float y, float l, float r2) =>
                horizontal.Any(r => Math.Abs((r.Y1 + r.Y2) / 2 - y) < 2.5f && Covers(r.X1, r.X2, l, r2));

            var taken = new bool[ys.Length - 1, xs.Length - 1];
            var cells = new List<TableCell>();
            for (var r = 0; r < ys.Length - 1; r++)
                for (var c = 0; c < xs.Length - 1; c++)
                {
                    if (taken[r, c]) continue;
                    int cs = 1, rs = 1;
                    while (c + cs < xs.Length - 1 && !taken[r, c + cs] && !Wall(xs[c + cs], ys[r], ys[r + 1])) cs++;
                    while (r + rs < ys.Length - 1 && !Floor(ys[r + rs], xs[c], xs[c + cs])
                           && Enumerable.Range(c + 1, cs - 1).All(k => !Wall(xs[k], ys[r + rs], ys[r + rs + 1]))) rs++;
                    for (var i = 0; i < rs; i++) for (var j = 0; j < cs; j++) taken[r + i, c + j] = true;

                    var area = RectangleF.FromLTRB(xs[c], ys[r], xs[c + cs], ys[r + rs]);
                    var content = inside.Where(a => area.Contains(a.Box.X + a.Box.Width / 2, Middle(a.Box))).ToList();
                    used.UnionWith(content);
                    var lines = BuildLines(content);
                    var paragraphs = BuildParagraphs(lines);
                    if (lines.Count > 0) paragraphs = paragraphs.Select(p => AlignInCell(p, area)).ToList();
                    cells.Add(new TableCell(r, c, cs, rs, [.. paragraphs]));
                }
            if (cells.Count < 2) { foreach (var a in inside) used.Remove(a); continue; }
            tables.Add(new TableBlock(box, xs, ys, cells));
        }
        return tables;
    }

    static float Area(List<RuleLine> rules) =>
        (rules.Max(r => Math.Max(r.X1, r.X2)) - rules.Min(r => Math.Min(r.X1, r.X2)))
        * (rules.Max(r => Math.Max(r.Y1, r.Y2)) - rules.Min(r => Math.Min(r.Y1, r.Y2)));

    static ParagraphBlock AlignInCell(ParagraphBlock p, RectangleF cell)
    {
        float before = p.Box.X - cell.X, after = cell.Right - p.Box.Right;
        var alignment = before > 12 && Math.Abs(before - after) < cell.Width * 0.08f ? BlockAlignment.Center
            : before > 12 && after < 10 ? BlockAlignment.Right : BlockAlignment.Left;
        return p with { Alignment = alignment, LeftIndent = 0, FirstLineIndent = 0, SpaceBefore = Math.Min(p.SpaceBefore, 6) };
    }

    static bool Covers(float a, float b, float from, float to)
    {
        var overlap = Math.Min(Math.Max(a, b), to) - Math.Max(Math.Min(a, b), from);
        return overlap > (to - from) * 0.6f;
    }

    static float[] Cluster(IEnumerable<float> values)
    {
        var result = new List<float>();
        foreach (var v in values.Order())
            if (result.Count == 0 || v - result[^1] > 4) result.Add(v);
        return [.. result];
    }

    static List<List<RuleLine>> Connected(List<RuleLine> rules)
    {
        const float t = 3;
        var boxes = rules.Select(r => RectangleF.FromLTRB(Math.Min(r.X1, r.X2) - t, Math.Min(r.Y1, r.Y2) - t,
            Math.Max(r.X1, r.X2) + t, Math.Max(r.Y1, r.Y2) + t)).ToList();
        var open = new HashSet<int>(Enumerable.Range(0, rules.Count));
        var result = new List<List<RuleLine>>();
        while (open.Count > 0)
        {
            var queue = new Queue<int>([open.First()]);
            open.Remove(queue.Peek());
            var component = new List<RuleLine>();
            while (queue.TryDequeue(out var i))
            {
                component.Add(rules[i]);
                foreach (var j in open.Where(j => boxes[i].IntersectsWith(boxes[j])).ToList())
                {
                    open.Remove(j);
                    queue.Enqueue(j);
                }
            }
            result.Add(component);
        }
        return result;
    }

    // ---------------------------------------------------------------- whole document

    /// <summary>Stands for the number of the page in a running header or footer.</summary>
    public const char PageNumber = '\uE000';

    sealed record MarginLine(int Page, Line Line, string Key, string[] Numbers)
    {
        /// <summary>The numbers of this line, with the one that is the page number marked as such.</summary>
        public string[] Pattern => Numbers.Select(n => n == $"{Page + 1}" ? PageNumber.ToString() : n).ToArray();

        public bool Fits(string[] pattern) => pattern.Length == Numbers.Length
            && pattern.Zip(Numbers).All(p => p.Second == (p.First[0] == PageNumber ? $"{Page + 1}" : p.First));
    }

    /// <summary>
    /// Text that repeats at the same height in the top or bottom margin of more than half of the pages is a running
    /// header or footer. Only the page number may differ: lines with another text (a chapter, an invoice number) stay
    /// in the body, because one header has to serve all pages. Removes the running text from the pages and returns it
    /// with <see cref="PageNumber"/> in the place of the number. A letterhead that repeats but touches the body text
    /// stays where it is.
    /// </summary>
    public static (List<TextAtom> Header, List<TextAtom> Footer) TakeRunningText(IReadOnlyList<PageContent> pages)
    {
        List<TextAtom> header = [], footer = [];
        if (pages.Count < 2) return (header, footer);

        var body = new List<Line>[pages.Count];
        var candidates = new List<MarginLine>();
        for (var i = 0; i < pages.Count; i++)
        {
            body[i] = [];
            var height = pages[i].Size.Height;
            // The top row of a table repeats on every page too, but belongs to the table.
            var tables = FindTables(pages[i].Rules, pages[i].Text, out _).Select(t => t.Box)
                .Where(t => t.Bottom > height * 0.12f && t.Y < height * 0.88f).ToList();
            foreach (var line in BuildLines(pages[i].Text))
                if (line.Box.Bottom >= height * 0.12f && line.Box.Y <= height * 0.88f
                    || tables.Any(t => t.Contains(line.Box.X + line.Box.Width / 2, Middle(line.Box)))) body[i].Add(line);
                else
                {
                    var text = LineText(line);
                    candidates.Add(new MarginLine(i, line, string.Concat(Digits().Replace(text, "#").Where(c => !char.IsWhiteSpace(c))),
                        Digits().Matches(text).Select(m => m.Value).ToArray()));
                }
        }

        var running = new List<(string[] Pattern, List<MarginLine> Lines)>();
        foreach (var group in candidates.GroupBy(c => (c.Key, Y: (int)Math.Round(c.Line.Baseline / 6))))
        {
            // A pattern that holds for most pages is among the first few, so there is no need to try them all.
            var (pattern, lines) = group.Select(c => c.Pattern).DistinctBy(p => string.Join(' ', p)).Take(20)
                .Select(p => (p, group.Where(c => c.Fits(p)).ToList())).MaxBy(p => p.Item2.Count);
            var on = lines.Select(c => c.Page).ToHashSet();
            if (on.Count < 2 || on.Count <= pages.Count * 0.5) continue;
            // Another text in the same place on more than a stray page: the title of a chapter, which is not that of all pages.
            var place = lines[0].Line;
            var others = candidates.Where(c => c.Page > 0 && !on.Contains(c.Page) && Math.Abs(c.Line.Baseline - place.Baseline) < 3
                && c.Line.Box.X < place.Right && c.Line.Right > place.Box.X).Select(c => c.Page).Distinct().Count();
            if (others <= pages.Count * 0.2) running.Add((pattern, lines));
        }
        foreach (var c in candidates.Except(running.SelectMany(r => r.Lines))) body[c.Page].Add(c.Line);

        bool IsHeader(MarginLine c) => c.Line.Box.Y < pages[c.Page].Size.Height / 2;
        bool TouchesBody(MarginLine c) => body[c.Page].Any(o => Math.Abs(o.Baseline - c.Line.Baseline) < c.Line.Size * 2.2f);
        foreach (var side in running.GroupBy(r => IsHeader(r.Lines[0])))
        {
            var all = side.SelectMany(r => r.Lines).ToList();
            if (all.Count(TouchesBody) >= all.Count * 0.3) continue;
            foreach (var (pattern, lines) in side) (side.Key ? header : footer).AddRange(MarkPageNumber(lines[0].Line.Atoms, pattern));
            foreach (var c in all)
                pages[c.Page].Text.RemoveAll(a => c.Line.Box.IntersectsWith(a.Box) && c.Line.Atoms.Any(x => x.Text == a.Text && x.Box.X == a.Box.X));
        }
        return (header, footer);
    }

    static IEnumerable<TextAtom> MarkPageNumber(List<TextAtom> atoms, string[] pattern)
    {
        var text = string.Concat(atoms.Select(a => a.Text)).ToCharArray();
        foreach (var (number, wanted) in Digits().Matches(new string(text)).Zip(pattern))
        {
            if (wanted[0] != PageNumber) continue;
            text.AsSpan(number.Index, number.Length).Clear(); // a number may be drawn digit by digit
            text[number.Index] = PageNumber;
        }
        var at = 0;
        foreach (var atom in atoms)
        {
            var part = new string(text, at, atom.Text.Length).Replace("\0", "");
            at += atom.Text.Length;
            if (part.Length > 0) yield return atom with { Text = part };
        }
    }

    /// <summary>
    /// Joins a paragraph that runs over a page break. Returns true when the pages were joined, so that the caller lets
    /// the text flow on instead of starting a new page.
    /// </summary>
    public static bool JoinAcrossPages(List<Block> previous, List<Block> next)
    {
        if (previous.Count == 0 || next.Count == 0
            || previous[^1] is not ParagraphBlock { TabStops.Count: 0, HeadingLevel: 0 } a
            || next[0] is not ParagraphBlock { TabStops.Count: 0, HeadingLevel: 0 } b) return false;
        var (last, first) = (a.Runs[^1], b.Runs[0]);
        if (last.Style.Font != first.Style.Font || Math.Abs(last.Style.Size - first.Style.Size) > 0.5f) return false;
        var end = last.Text.TrimEnd();
        if (end.Length == 0 || ".!?:".Contains(end[^1]) || !char.IsLower(first.Text.TrimStart().FirstOrDefault())) return false;

        var glue = end[^1] == '-' && !CompoundStart().IsMatch(end) ? end[..^1] : end + " ";
        previous[^1] = a with { Runs = [.. a.Runs.SkipLast(1), last with { Text = glue }, .. b.Runs] };
        next.RemoveAt(0);
        return true;
    }

    public static List<ParagraphBlock> Paragraphs(List<TextAtom> atoms) => BuildParagraphs(BuildLines(atoms));

    /// <summary>Paragraphs clearly larger than the body text become heading 1 to 3, by size.</summary>
    public static void MarkHeadings(IEnumerable<Block> blocks)
    {
        var paragraphs = blocks.OfType<ParagraphBlock>().Where(p => p.Text.Trim().Length > 0).ToList();
        if (paragraphs.Count < 3) return;
        var body = paragraphs.SelectMany(p => p.Runs).GroupBy(r => MathF.Round(r.Style.Size, 1))
            .MaxBy(g => g.Sum(r => r.Text.Length))!.Key;
        var candidates = paragraphs.Where(p => p.MaxSize > body * 1.15f && p.Text.Length < 160 && p.TabStops.Count == 0).ToList();
        var sizes = candidates.Select(p => MathF.Round(p.MaxSize)).Distinct().OrderDescending().Take(3).ToList();
        foreach (var p in candidates) p.HeadingLevel = sizes.IndexOf(MathF.Round(p.MaxSize)) + 1;
    }

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();

    static IEnumerable<TResult> Pairwise<T, TResult>(this IEnumerable<T> source, Func<T, T, TResult> selector) =>
        source.Zip(source.Skip(1), selector);
}
