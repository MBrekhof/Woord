using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Woord.Pdf;

/// <summary>
/// Finds the photos, charts and logos in a scan. Its text becomes real text, so the picture of the page has to go;
/// whatever is drawn outside the text would be lost with it and is cut out instead.
/// </summary>
static class ScanPictures
{
    const int Cell = 8, Paper = 160, Contrast = 48;
    const float SmallestSide = 36, SmallestDensity = 0.15f;

    /// <summary>
    /// The areas, in points, that hold something else than text. Null when the page is not dark on light: that is a
    /// photo, not a sheet of paper. Thin drawings count when there is no text in them: a signature, but not a grid of lines.
    /// </summary>
    public static List<RectangleF>? Find(Bitmap render, SizeF page, IReadOnlyCollection<RectangleF> text)
    {
        var scale = Math.Min(1, 1200 / Math.Max(page.Width, page.Height)); // pixels per point
        int width = Math.Max(1, (int)(page.Width * scale)), height = Math.Max(1, (int)(page.Height * scale));
        var light = Lightness(render, width, height);

        var paper = light.GroupBy(v => v / 16).MaxBy(g => g.Count())!.Key * 16 + 8;
        if (paper < Paper) return null;

        var ink = light.Select(v => Math.Abs(v - paper) > Contrast).ToArray();
        // The edge of a scan is often a dark rim.
        Erase(new Rectangle(0, 0, width, height / 50));
        Erase(new Rectangle(0, height - height / 50, width, height / 50 + 1));
        Erase(new Rectangle(0, 0, width / 50, height));
        Erase(new Rectangle(width - width / 50, 0, width / 50 + 1, height));
        foreach (var t in text)
        {
            var box = RectangleF.Inflate(t, 2, 3);
            Erase(Rectangle.FromLTRB((int)(box.X * scale), (int)(box.Y * scale), (int)MathF.Ceiling(box.Right * scale), (int)MathF.Ceiling(box.Bottom * scale)));
        }

        return Areas()
            .Where(a => a.Width >= SmallestSide * scale && a.Height >= SmallestSide * scale && Ink(a) >= a.Width * a.Height * SmallestDensity || IsSignature(a))
            .Select(a => new RectangleF(a.X / scale, a.Y / scale, a.Width / scale, a.Height / scale))
            .ToList();

        // Wide and high enough to be neither a speck nor a line that is a bit askew.
        bool IsSignature(Rectangle a) => a.Width >= SmallestSide * scale && a.Height >= 3 * Cell && a.Width < a.Height * 12 && Ink(a) >= 60
            && !text.Any(t => a.Contains((int)((t.X + t.Width / 2) * scale), (int)((t.Y + t.Height / 2) * scale)));

        void Erase(Rectangle r)
        {
            r.Intersect(new Rectangle(0, 0, width, height));
            for (var y = r.Top; y < r.Bottom; y++) Array.Clear(ink, y * width + r.Left, r.Width);
        }

        int Ink(Rectangle r)
        {
            var count = 0;
            for (var y = r.Top; y < r.Bottom; y++)
                for (var x = r.Left; x < r.Right; x++)
                    if (ink[y * width + x]) count++;
            return count;
        }

        List<Rectangle> Areas()
        {
            int columns = (width + Cell - 1) / Cell, rows = (height + Cell - 1) / Cell;
            Rectangle Square(int x, int y) => Rectangle.Intersect(new(x * Cell, y * Cell, Cell, Cell), new(0, 0, width, height));
            var open = new HashSet<(int X, int Y)>();
            for (var y = 0; y < rows; y++) for (var x = 0; x < columns; x++) if (Ink(Square(x, y)) >= 4) open.Add((x, y));

            var areas = new List<Rectangle>();
            while (open.Count > 0)
            {
                var start = open.First();
                open.Remove(start);
                var queue = new Queue<(int X, int Y)>([start]);
                var area = Square(start.X, start.Y);
                while (queue.TryDequeue(out var c))
                {
                    area = Rectangle.Union(area, Square(c.X, c.Y));
                    for (var dy = -1; dy <= 1; dy++)
                        for (var dx = -1; dx <= 1; dx++)
                            if (open.Remove((c.X + dx, c.Y + dy))) queue.Enqueue((c.X + dx, c.Y + dy));
                }
                // Overlapping areas would be cut out twice.
                for (var i = areas.FindIndex(a => a.IntersectsWith(area)); i >= 0; i = areas.FindIndex(a => a.IntersectsWith(area)))
                {
                    area = Rectangle.Union(area, areas[i]);
                    areas.RemoveAt(i);
                }
                areas.Add(area);
            }
            return areas;
        }
    }

    public static bool IsBlank(Bitmap render)
    {
        var light = Lightness(render, 200, 200);
        return light.Max() - light.Min() < 16;
    }

    static byte[] Lightness(Bitmap source, int width, int height)
    {
        using var small = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(small))
        {
            g.Clear(Color.White);
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
            g.DrawImage(source, 0, 0, width, height);
        }
        var data = small.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var pixels = new byte[width * height * 4];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length); // 32 bits per pixel, so a row has no padding
            var result = new byte[width * height];
            for (var i = 0; i < result.Length; i++)
                result[i] = (byte)((pixels[i * 4] * 11 + pixels[i * 4 + 1] * 59 + pixels[i * 4 + 2] * 30) / 100);
            return result;
        }
        finally { small.UnlockBits(data); }
    }
}
