using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Woord.Ai;

public enum ChartKind { Column, Bar, Line, Area, Pie, Doughnut, Scatter }

/// <summary>Why there is no chart. The message goes to the model, so it never quotes a value from the CSV or database.</summary>
public sealed class ChartException(string message) : Exception(message);

public sealed record ChartSeries(string Name, double?[] Values);

/// <summary>The numbers of a chart: a label for every group, and per series a value for every group.</summary>
public sealed partial record ChartNumbers(string[] Labels, ChartSeries[] Series)
{
    public const int MaxGroups = 50, MaxPoints = 1000;

    /// <summary>For a scatter: the labels as numbers.</summary>
    public double[]? X { get; init; }

    // ---------------------------------------------------------------- from the model

    /// <summary>A Markdown table: the names of the series on top, the labels in the first column.</summary>
    public static ChartNumbers FromTable(string table)
    {
        var rows = Rows(table);
        if (rows.Count > 1 && rows[1].All(c => Ruler().IsMatch(c))) rows.RemoveAt(1);
        if (rows.Count < 2 || rows[0].Length < 2) throw new ChartException("The data has to be a Markdown table: the names of the series in the first row, the labels in the first column.");
        var (head, body) = (rows[0], rows[1..]);
        var wrong = body.FindIndex(r => r.Length != head.Length);
        if (wrong >= 0) throw new ChartException($"Row {wrong + 1} of the data has {body[wrong].Length} cells and the first row has {head.Length}.");
        double? Number(string cell) => cell.Length == 0 ? null
            : Plain.Read(cell) ?? throw new ChartException($"\"{cell}\" is not a number. Write numbers with a decimal point, without a thousands separator or unit, and leave a cell empty when there is no value.");
        return new([.. body.Select(r => r[0])], [.. Enumerable.Range(1, head.Length - 1).Select(c => new ChartSeries(head[c], [.. body.Select(r => Number(r[c]))]))])
        {
            X = AllOrNone(body.Select(r => Plain.Read(r[0])))
        };
    }

    public static double[]? AllOrNone(IEnumerable<double?> numbers)
    {
        var all = numbers.ToList();
        return all.All(n => n != null) ? [.. all.Select(n => n!.Value)] : null;
    }

    static List<string[]> Rows(string table)
    {
        string[] lines = [.. table.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
        // The pipes around a table may be left out. A single line does not tell: there it could be an empty cell.
        if (lines.All(l => l.StartsWith('|'))) lines = [.. lines.Select(l => l[1..])];
        if (lines.All(l => l.EndsWith('|') && !l.EndsWith("\\|"))) lines = [.. lines.Select(l => l[..^1])];
        return [.. lines.Select(l => Pipe().Split(l).Select(c => c.Trim().Replace("\\|", "|")).ToArray())];
    }

    // ---------------------------------------------------------------- from the CSV or database

    /// <summary>Calculates the numbers from the rows. <paramref name="report"/> tells how many there were, never which.</summary>
    public static ChartNumbers FromRecords(DataTable records, string groupBy, string calculation, string[] values, int top, bool scatter, out string report)
    {
        calculation = calculation.Trim().ToLowerInvariant();
        if (calculation is not ("sum" or "count" or "average" or "none")) throw new ChartException("The calculation has to be sum, count, average or none.");
        if (top < 0) throw new ChartException("top cannot be negative.");
        DataColumn Column(string name) => records.Columns[name.Trim()] ?? throw new ChartException($"There is no column \"{name}\" in the data. list_merge_fields gives the names.");
        var group = Column(groupBy);
        var columns = calculation == "count" ? [] : values.Select(Column).ToArray();
        if (calculation != "count" && columns.Length == 0) throw new ChartException($"Which column has the values? Only count works without one.");

        var notes = new List<string>();
        var numbers = columns.Select(c => Numbers(records, c, notes)).ToArray();
        var x = scatter ? Numbers(records, group, notes) : null;
        var rows = Enumerable.Range(0, records.Rows.Count).Where(r => x == null || x[r] != null).ToList();
        var skipped = records.Rows.Count - rows.Count;
        var labels = LabelsOf(records, group);

        // Every point: the rows it is made of.
        var points = calculation == "none" ? rows.Select(r => new List<int> { r }).ToList()
            : scatter ? [.. rows.GroupBy(r => x![r]!.Value).Select(g => g.ToList())]
            : [.. rows.GroupBy(r => labels[r].Text, StringComparer.Ordinal).Select(g => g.ToList())];
        double? Value(List<int> point, double?[]? of)
        {
            if (of == null) return point.Count;
            var filled = point.Select(r => of[r]).OfType<double>().ToList();
            if (filled.Count == 0) return null;
            var result = calculation == "average" ? filled.Average() : filled.Sum();
            return double.IsFinite(result) ? result : throw new ChartException("The numbers are too large to calculate with.");
        }
        List<double?[]?> sources = calculation == "count" ? [null] : [.. numbers];
        var all = points.Count;
        if (top > 0) points = [.. points.OrderByDescending(p => Value(p, sources[0]) ?? double.NegativeInfinity).Take(top)];
        else if (calculation != "none")
        {
            points = [.. points.OrderBy(p => x != null ? x[p[0]]!.Value : labels[p[0]].Sort)]; // those with the same value stay as they come
        }

        var what = calculation == "none" || scatter ? "points" : "groups";
        report = $"{(points.Count < all ? $"The {points.Count} largest of {all}" : points.Count)} {what} from {records.Rows.Count} rows.";
        if (skipped > 0) report += $" {skipped} rows have no {group.ColumnName} and were skipped.";
        for (var c = 0; c < columns.Length; c++)
            if (rows.Count(r => numbers[c][r] == null) is > 0 and var empty) report += $" {empty} rows have no {columns[c].ColumnName}; those were not counted in.";
        report = string.Join(" ", [report, .. notes]);

        return new([.. points.Select(p => labels[p[0]].Text)],
            [.. sources.Select((s, i) => new ChartSeries(s == null ? "Count" : columns[i].ColumnName, [.. points.Select(p => Value(p, s))]))])
        { X = x == null ? null : [.. points.Select(p => x[p[0]]!.Value)] };
    }

    /// <summary>The whole column as numbers, with a note when it is not certain how to read them.</summary>
    static double?[] Numbers(DataTable records, DataColumn column, List<string> notes)
    {
        var cells = records.Rows.Cast<DataRow>().Select(r => r[column]).ToList();
        var numbers = ReadColumn(cells, out var wrong, out var uncertain) ?? throw new ChartException($"{wrong} of {cells.Count(c => !IsEmpty(c))} values in {column.ColumnName} are not numbers.");
        if (uncertain) notes.Add($"The numbers in {column.ColumnName} can be read in two ways, because it is not certain whether the point or the comma separates thousands. Tell the user to check whether they are right.");
        return numbers;
    }

    /// <summary>
    /// Reads everything one way: as Windows is set, or else with the decimal sign of Windows, or else with the other one. Null when
    /// no way fits all that is filled in. Uncertain when another way would give other numbers, as with 1.234.
    /// </summary>
    public static double?[]? ReadColumn(IReadOnlyList<object> cells, out int wrong, out bool uncertain)
    {
        var format = CultureInfo.CurrentCulture.NumberFormat;
        var (point, comma) = (new Reader(".", ","), new Reader(",", "."));
        Reader[] readers = [new(format.NumberDecimalSeparator, format.NumberGroupSeparator), .. format.NumberDecimalSeparator == "," ? new[] { comma, point } : [point, comma]];
        var tries = readers.Select(r => cells.Select(r.Read).ToArray()).Select(n => (Numbers: n, Wrong: n.Where((v, i) => v == null && !IsEmpty(cells[i])).Count())).ToList();
        wrong = tries.Min(t => t.Wrong);
        var fits = tries.Where(t => t.Wrong == 0).Select(t => t.Numbers).ToList();
        uncertain = fits.Any(f => !f.SequenceEqual(fits[0]));
        return fits.FirstOrDefault();
    }

    static bool IsEmpty(object cell) => cell is DBNull || cell is string text && string.IsNullOrWhiteSpace(text);

    static readonly Reader Plain = new(".", null);

    /// <summary>Stricter than .NET, which reads 10.5 as 105 where the point separates thousands.</summary>
    sealed class Reader(string point, string? comma)
    {
        readonly Regex shape = new($@"^[+-]?(?:(?:{(string.IsNullOrEmpty(comma) ? "" : $"[1-9][0-9]{{0,2}}(?:{Regex.Escape(comma)}[0-9]{{3}})+|")}[0-9]+)(?:{Regex.Escape(point)}[0-9]+)?|{Regex.Escape(point)}[0-9]+)$");

        public double? Read(object cell)
        {
            double number;
            if (cell is string text)
            {
                text = text.Trim();
                if (!shape.IsMatch(text)) return null;
                if (!string.IsNullOrEmpty(comma)) text = text.Replace(comma, "");
                number = double.Parse(text.Replace(point, "."), NumberStyles.Float, CultureInfo.InvariantCulture);
            }
            else if (Type.GetTypeCode(cell.GetType()) is >= TypeCode.SByte and <= TypeCode.Decimal) number = Convert.ToDouble(cell, CultureInfo.InvariantCulture);
            else return null; // also true and false
            return double.IsFinite(number) ? number : null;
        }
    }

    /// <summary>Without a time when no date in the column has one.</summary>
    public static string DateFormat(IEnumerable<object> cells)
    {
        var dates = cells.OfType<DateTime>().ToList();
        return dates.All(d => d.TimeOfDay == default) ? "d" : dates.All(d => d.Second == 0) ? "g" : "G";
    }

    /// <summary>What to print for every row, and what to sort it by: only when the whole column is numbers or dates.</summary>
    static (string Text, double Sort)[] LabelsOf(DataTable records, DataColumn column)
    {
        var cells = records.Rows.Cast<DataRow>().Select(r => r[column]).ToList();
        var culture = CultureInfo.CurrentCulture;
        var format = DateFormat(cells);
        double? Moment(object cell) => cell is DateTime date ? date.Ticks
            // Only with a full year, or age groups such as 1-5 and 6-10 would be dates as well.
            : cell is string text && Year().IsMatch(text) && DateTime.TryParse(text, culture, out var read) ? read.Ticks : null;
        var sort = ReadColumn(cells, out _, out _) ?? [.. cells.Select(Moment)];
        var sorted = sort.Where((s, i) => s == null && !IsEmpty(cells[i])).Any() is false;
        return [.. cells.Select((cell, i) => (cell switch
        {
            _ when IsEmpty(cell) => "-",
            DateTime date => date.ToString(format, culture),
            string text => text.Trim(),
            decimal number => number.ToString("G29", culture), // 10 and 10.00 are one group
            _ => Convert.ToString(cell, culture) ?? "-"
        }, sorted ? sort[i] ?? double.PositiveInfinity : 0))]; // what is empty comes last
    }

    // ---------------------------------------------------------------- what a chart can show

    public void Check(ChartKind? kind, bool limit = true)
    {
        if (Series.Length == 0 || Labels.Length == 0 || Series.All(s => s.Values.All(v => v == null))) throw new ChartException("There are no values to show.");
        if (kind == ChartKind.Scatter)
        {
            if (X == null) throw new ChartException("A scatter chart needs numbers in the first column, for the horizontal axis.");
            if (limit && Labels.Length > MaxPoints) throw new ChartException($"{Labels.Length} points are too many for a chart; {MaxPoints} is the most.");
            return;
        }
        if (limit && Labels.Length > MaxGroups) throw new ChartException($"{Labels.Length} groups are too many for a chart; {MaxGroups} is the most. Group by something else, or show only the largest, such as a top 10.");
        if (kind is not (ChartKind.Pie or ChartKind.Doughnut)) return;
        if (Series.Length > 1) throw new ChartException("A pie or doughnut shows one series. Choose one, or take another type.");
        if (Series[0].Values.Any(v => v < 0)) throw new ChartException("A pie or doughnut cannot show negative values. Take another type.");
        if (Series[0].Values.All(v => v is null or 0)) throw new ChartException("All values are 0, so a pie or doughnut would be empty.");
    }

    [GeneratedRegex(@"(?<!\\)\|")] private static partial Regex Pipe();
    [GeneratedRegex(@"\b[0-9]{4}\b")] private static partial Regex Year();
    [GeneratedRegex(@"^:?-+:?$")] private static partial Regex Ruler();
}
