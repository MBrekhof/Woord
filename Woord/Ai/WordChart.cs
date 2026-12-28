using System.Text.RegularExpressions;
using DevExpress.Spreadsheet;
using DevExpress.Spreadsheet.Charts;
using NewChart = DevExpress.XtraRichEdit.API.Native.ChartType;
using Shape = DevExpress.XtraRichEdit.API.Native.Shape;

namespace Woord.Ai;

/// <summary>
/// The chart of Word itself, with its data sheet. Changing one that is in the document cannot be undone and does not even
/// count as a change, so <see cref="DocumentTools"/> does that on a copy.
/// </summary>
static partial class WordChart
{
    const string TooSpecial = "The data of this chart is laid out in a way that nothing can be left out safely (formulas, hidden rows, or series that do not share their labels). Give all its new numbers in data instead.";

    static readonly Dictionary<ChartKind, (NewChart New, ChartType Type)> Types = new()
    {
        [ChartKind.Column] = (NewChart.ColumnClustered, ChartType.ColumnClustered),
        [ChartKind.Bar] = (NewChart.BarClustered, ChartType.BarClustered),
        [ChartKind.Line] = (NewChart.LineMarker, ChartType.LineMarker),
        [ChartKind.Area] = (NewChart.Area, ChartType.Area),
        [ChartKind.Pie] = (NewChart.Pie, ChartType.Pie),
        [ChartKind.Doughnut] = (NewChart.Doughnut, ChartType.Doughnut),
        [ChartKind.Scatter] = (NewChart.ScatterMarkers, ChartType.ScatterMarkers)
    };

    public static NewChart New(ChartKind kind) => Types[kind].New;

    static ChartObject Chart(Shape shape) => (ChartObject)shape.ChartFormat.Chart;

    /// <summary>Null for what is not one of our seven, such as a bubble chart or columns with a line through them.</summary>
    public static ChartKind? KindOf(Shape shape)
    {
        var chart = Chart(shape);
        ChartType[] types = chart.Series.Count == 0 ? [chart.ChartType] : [.. chart.Series.Select(s => s.SeriesType).Distinct()];
        ChartKind?[] kinds = [.. types.Select(Kind).Distinct()];
        return kinds.Length == 1 ? kinds[0] : null;
    }

    static ChartKind? Kind(ChartType type)
    {
        if (type is ChartType.PieOfPie or ChartType.BarOfPie) return null;
        foreach (var kind in Enum.GetValues<ChartKind>())
            if (type.ToString().StartsWith(kind.ToString(), StringComparison.Ordinal)) return kind;
        return null;
    }

    /// <summary>Type and title, for the model. A title that is taken from the data sheet may be a value of the CSV or database, so that one is left out.</summary>
    public static string Describe(Shape shape)
    {
        var chart = Chart(shape);
        var type = KindOf(shape)?.ToString().ToLowerInvariant() ?? chart.ChartType.ToString();
        return chart.Title is { Visible: true, TextType: ChartTextType.Value } title ? $"{type}, \"{title.PlainText.ReplaceLineEndings(" ")}\"" : $"{type}, no title";
    }

    public static void SetTitle(Shape shape, string title)
    {
        title = title.ReplaceLineEndings(" ").Trim();
        var chart = Chart(shape);
        chart.Title.SetValue(Markup().Replace(title, "< "));
        chart.Title.Visible = title.Length > 0;
        shape.AltText = title;
    }

    public static void ChangeKind(Shape shape, ChartKind kind)
    {
        var chart = Chart(shape);
        chart.ChangeType(Types[kind].Type);
        if (NeedsLegend(chart, kind)) chart.Legend.Visible = true;
        SetStart(chart, kind);
    }

    /// <summary>
    /// The reader compares the length of columns, bars and areas, so those start at 0. By itself DevExpress starts just below the lowest value when all are
    /// close together, and then 23 looks twice as much as 20.
    /// </summary>
    static void SetStart(ChartObject chart, ChartKind kind)
    {
        if (chart.PrimaryAxes.LastOrDefault(a => a.AxisType == AxisType.Value)?.Scaling is not { LogScale: false } scale || chart.Series.Any(s => !s.Values.IsRange)) return;
        if (kind is ChartKind.Column or ChartKind.Bar or ChartKind.Area && (scale.AutoMax || scale.Max > 0)
            && chart.Series.All(s => s.Values.RangeValue.All(c => !c.Value.IsNumeric || c.Value.NumericValue >= 0))) (scale.AutoMin, scale.Min) = (false, 0);
        else if (!scale.AutoMin && scale.Min == 0) scale.AutoMin = true; // from when it had another type or other numbers
    }

    /// <summary>One series says it all in the title; a pie needs the legend to tell its slices apart.</summary>
    static bool NeedsLegend(ChartObject chart, ChartKind kind) => chart.Series.Count > 1 || kind is ChartKind.Pie or ChartKind.Doughnut;

    /// <summary>Replaces everything in the data sheet by these numbers.</summary>
    public static void Fill(Shape shape, ChartNumbers numbers)
    {
        var kind = KindOf(shape) ?? throw new ChartException("This kind of chart cannot get new numbers. Give a type as well.");
        numbers.Check(kind);
        var (chart, sheet) = (Chart(shape), (Worksheet)shape.ChartFormat.Worksheet);
        foreach (var each in sheet.Workbook.Worksheets) each.Clear(each.GetUsedRange()); // Word shows the sheet, so nothing old may stay
        var (rows, columns) = (numbers.Labels.Length, numbers.Series.Length);
        for (var r = 0; r < rows; r++)
            // As text, because a column of years would be taken for a series.
            sheet.Cells[r + 1, 0].Value = kind == ChartKind.Scatter ? numbers.X![r] : numbers.Labels[r];
        for (var c = 0; c < columns; c++)
        {
            sheet.Cells[0, c + 1].Value = numbers.Series[c].Name;
            for (var r = 0; r < rows; r++)
                if (numbers.Series[c].Values[r] is { } value) sheet.Cells[r + 1, c + 1].Value = value;
        }
        if (kind == ChartKind.Scatter)
        {
            chart.Series.Clear();
            for (var c = 1; c <= columns; c++)
                chart.Series.Add(sheet.Range.FromLTRB(0, 1, 0, rows), sheet.Range.FromLTRB(c, 1, c, rows)).SeriesName.SetReference(sheet.Range.FromLTRB(c, 0, c, 0));
        }
        else chart.SelectData(sheet.Range.FromLTRB(0, 0, columns, rows), ChartDataDirection.Column);
        chart.Legend.Visible = NeedsLegend(chart, kind);
        SetStart(chart, kind);
    }

    // ---------------------------------------------------------------- what is there

    /// <summary>Where the numbers are, when it is as plain as Word makes it: one row or column of labels, and the series beside it.</summary>
    sealed record Layout(Worksheet Sheet, bool Down, CellRange Labels, CellRange[] Values)
    {
        public static Layout Of(ChartObject chart)
        {
            var series = chart.Series.ToList();
            if (series.Count == 0 || series.Any(s => !s.Values.IsRange || !s.Arguments.IsRange)) throw new ChartException(TooSpecial);
            var labels = series[0].Arguments.RangeValue;
            CellRange[] values = [.. series.Select(s => s.Values.RangeValue)];
            var down = labels.RowCount > 1 || labels.ColumnCount == 1 && labels.TopRowIndex == values[0].TopRowIndex;
            bool Aligned(CellRange range) => range.Areas.Count == 1 && range.Worksheet.Name == labels.Worksheet.Name && (down
                ? range.ColumnCount == 1 && (range.TopRowIndex, range.BottomRowIndex) == (labels.TopRowIndex, labels.BottomRowIndex)
                : range.RowCount == 1 && (range.LeftColumnIndex, range.RightColumnIndex) == (labels.LeftColumnIndex, labels.RightColumnIndex));
            static bool Shown(CellRange range) => Enumerable.Range(range.TopRowIndex, range.RowCount).All(r => range.Worksheet.Rows[r].Visible)
                && Enumerable.Range(range.LeftColumnIndex, range.ColumnCount).All(c => range.Worksheet.Columns[c].Visible); // Word does not draw what is hidden
            int Line(CellRange range) => down ? range.LeftColumnIndex : range.TopRowIndex;
            var plain = Aligned(labels) && values.All(Aligned)
                && series.All(s => Aligned(s.Arguments.RangeValue) && Line(s.Arguments.RangeValue) == Line(labels))
                && values.Select(Line).Append(Line(labels)).Distinct().Count() == values.Length + 1
                && values.Append(labels).All(Shown);
            return plain ? new(labels.Worksheet, down, labels, values) : throw new ChartException(TooSpecial);
        }
    }

    /// <summary>The numbers as they are now, to check whether the chart can show them.</summary>
    public static ChartNumbers Read(Shape shape)
    {
        var chart = Chart(shape);
        var layout = Layout.Of(chart);
        double? Number(Cell cell) => cell.Value.IsNumeric ? cell.Value.NumericValue : cell.Value.IsEmpty ? null : throw new ChartException(TooSpecial);
        return new([.. Cells(layout.Labels).Select(c => c.DisplayText)], [.. layout.Values.Select((v, i) => new ChartSeries(chart.Series[i].SeriesName.PlainText, [.. Cells(v).Select(Number)]))])
        {
            X = ChartNumbers.AllOrNone(Cells(layout.Labels).Select(c => c.Value.IsNumeric ? c.Value.NumericValue : (double?)null))
        };
    }

    static Cell[] Cells(CellRange range) =>
        [.. from r in Enumerable.Range(range.TopRowIndex, range.RowCount) from c in Enumerable.Range(range.LeftColumnIndex, range.ColumnCount) select range.Worksheet.Cells[r, c]];

    /// <summary>Before it becomes a scatter: labels such as "2024" become the numbers they are. Otherwise it would count 1, 2, 3.</summary>
    public static void MakeLabelsNumbers(Shape shape)
    {
        var cells = Cells(Layout.Of(Chart(shape)).Labels);
        var read = ChartNumbers.ReadColumn([.. cells.Select(c => c.Value.IsNumeric ? c.Value.NumericValue : (object)c.DisplayText)], out _, out var uncertain);
        if (uncertain) throw new ChartException("The labels can be read as numbers in two ways, because it is not certain whether the point or the comma separates thousands. Give all the numbers in data.");
        if (read == null || ChartNumbers.AllOrNone(read) is not { } numbers) return;
        for (var i = 0; i < cells.Length; i++) cells[i].Value = numbers[i];
    }

    /// <summary>Takes groups and series out of the chart and of its data sheet, where Word would still show them.</summary>
    public static void LeaveOut(Shape shape, string[] leaveOut, string[] keep)
    {
        var chart = Chart(shape);
        var layout = Layout.Of(chart);
        if (KindOf(shape) == null || chart.Title.TextType == ChartTextType.Reference || layout.Sheet.GetUsedRange().Any(c => c.HasFormula)
            || chart.Series.Any(s => s.CustomDataLabels.Range != null || s.ErrorBars.Any(e => e.ValueType == ErrorBarValueType.Custom))) throw new ChartException(TooSpecial);
        var before = Read(shape);
        string[] groups = [.. Cells(layout.Labels).Select(c => c.DisplayText)], series = [.. chart.Series.Select(s => s.SeriesName.PlainText)];

        // Which there are is not told: they may be values of the CSV or database.
        (int[] Groups, int[] Series) Find(string[] names)
        {
            List<int> inGroups = [], inSeries = [];
            foreach (var name in names)
            {
                int[] Among(string[] all) => [.. Enumerable.Range(0, all.Length).Where(i => string.Equals(all[i].Trim(), name.Trim(), StringComparison.CurrentCultureIgnoreCase))];
                var (g, s) = (Among(groups), Among(series));
                if (g.Length + s.Length == 0) throw new ChartException($"There is no group or series \"{name}\" in this chart. Ask the user for the exact name.");
                if (g.Length > 0 && s.Length > 0) throw new ChartException($"Both a group and a series are called \"{name}\". Give all the new numbers in data instead.");
                inGroups.AddRange(g);
                inSeries.AddRange(s);
            }
            return ([.. inGroups], [.. inSeries]);
        }
        var (gone, kept) = (Find(leaveOut), Find(keep));
        int[] Gone(int count, int[] leave, int[] stay) => [.. Enumerable.Range(0, count).Where(i => leave.Contains(i) || stay.Length > 0 && !stay.Contains(i)).OrderDescending()];
        var (goneGroups, goneSeries) = (Gone(groups.Length, gone.Groups, kept.Groups), Gone(series.Length, gone.Series, kept.Series));
        if (goneGroups.Length == groups.Length || goneSeries.Length == series.Length) throw new ChartException("Nothing would be left in the chart.");

        var (first, lines) = (layout.Down ? layout.Labels.TopRowIndex : layout.Labels.LeftColumnIndex, layout.Values.Select(v => layout.Down ? v.LeftColumnIndex : v.TopRowIndex).ToArray());
        void Remove(int index, bool row)
        {
            if (row) layout.Sheet.Rows.Remove(index); else layout.Sheet.Columns.Remove(index);
        }
        foreach (var i in goneSeries) chart.Series[i].Delete();
        foreach (var line in goneSeries.Select(i => lines[i]).OrderDescending()) Remove(line, row: !layout.Down);
        foreach (var i in goneGroups) Remove(first + i, row: layout.Down);

        T[] Left<T>(T[] all, int[] gone) => [.. all.Where((_, i) => !gone.Contains(i))];
        var (now, stays) = (Read(shape), Left(before.Series, goneSeries));
        if (!now.Labels.SequenceEqual(Left(groups, goneGroups)) || now.Series.Length != stays.Length
            || now.Series.Zip(stays).Any(s => s.First.Name != s.Second.Name || !s.First.Values.SequenceEqual(Left(s.Second.Values, goneGroups))))
            throw new ChartException(TooSpecial);
        SetStart(chart, KindOf(shape)!.Value);
    }

    /// <summary>DevExpress draws a title with tags such as &lt;b&gt; as markup.</summary>
    [GeneratedRegex(@"<(?=[A-Za-z/])")] private static partial Regex Markup();
}
