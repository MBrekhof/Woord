using System.Data;
using System.Globalization;
using Woord.Ai;

namespace Woord.Tests;

public class ChartNumbersTests
{
    static DataTable Table(string[] columns, params object?[][] rows)
    {
        var table = new DataTable();
        foreach (var column in columns) table.Columns.Add(column, typeof(object));
        foreach (var row in rows) table.Rows.Add([.. row.Select(v => v ?? DBNull.Value)]);
        return table;
    }

    static DataTable Column(params object?[] values) => Table(["G", "V"], [.. values.Select((v, i) => new[] { $"g{i}", v })]);

    static void In(string culture, Action test)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(culture, useUserOverride: false);
        try { test(); }
        finally { CultureInfo.CurrentCulture = before; }
    }

    static string Show(ChartNumbers numbers) => string.Join(" ", numbers.Labels.Select((l, i) => $"{l}={string.Join("/", numbers.Series.Select(s => s.Values[i]?.ToString(CultureInfo.InvariantCulture) ?? "."))}"));

    static ChartNumbers From(DataTable table, string calculation = "none", string values = "V", int top = 0, bool scatter = false, string group = "G") =>
        ChartNumbers.FromRecords(table, group, calculation, values.Split(','), top, scatter, out _);

    // ---------------------------------------------------------------- a table of the model

    [Fact]
    public void Reads_a_markdown_table() => In("nl-NL", () =>
    {
        var numbers = ChartNumbers.FromTable("|  | 2025 | A\\|B |\n|---|:--:|---|\n| Q1 | 10.5 | -3 |\n\n| Q2 | | 0 |");
        Assert.Equal(["2025", "A|B"], numbers.Series.Select(s => s.Name));
        Assert.Equal("Q1=10.5/-3 Q2=./0", Show(numbers));
        Assert.Null(numbers.X);
        Assert.Equal([1.5, 2], ChartNumbers.FromTable("x | y\n1.5 | 1\n2 | 4").X!);
    });

    [Theory]
    [InlineData(" | 2025 | 2026\n---|---|---\nQ1 | 10 | 14\nQ2 | 3 | ", "2025,2026", "Q1=10/14 Q2=3/.")] // no pipes around it
    [InlineData(" | 2025 | 2026\n---|---|---\n | 10 | 14", "2025,2026", "=10/14")]
    [InlineData("| | 2025 | 2026\n|---|---|---\n| Q1 | 10 | 14", "2025,2026", "Q1=10/14")]
    [InlineData("| | a |\n| x | 1 |", "a", "x=1")] // no line under the names
    public void Reads_a_table_without_all_its_pipes(string table, string series, string expected)
    {
        var numbers = ChartNumbers.FromTable(table);
        Assert.Equal((series, expected), (string.Join(",", numbers.Series.Select(s => s.Name)), Show(numbers)));
    }

    [Theory]
    [InlineData("| | a |\n|---|---|\n| x | 1 |\n| - | - |", "\"-\" is not a number")]
    [InlineData("| | a |\n|---|---|\n| x | 1,000 |", "\"1,000\" is not a number")]
    [InlineData("| | a |\n|---|---|\n| x | NaN |", "\"NaN\" is not a number")]
    [InlineData("| | a |\n|---|---|\n| x | 1e500 |", "\"1e500\" is not a number")]
    [InlineData("| | a |\n|---|---|\n| x | € 5 |", "\"€ 5\" is not a number")]
    [InlineData("| | a |\n|---|---|\n| x | 1 | 2 |", "Row 1 of the data has 3 cells and the first row has 2")]
    [InlineData("just text", "has to be a Markdown table")]
    [InlineData("", "has to be a Markdown table")]
    public void Refuses_a_table_that_is_not_clear(string table, string reason) =>
        Assert.Contains(reason, Assert.Throws<ChartException>(() => ChartNumbers.FromTable(table)).Message);

    // ---------------------------------------------------------------- numbers written as text

    [Theory]
    [InlineData("nl-NL", "1234,5|10", "1234.5|10", false)]
    [InlineData("nl-NL", "1.234,50|10", "1234.5|10", false)]
    [InlineData("nl-NL", "10.5|9.25", "10.5|9.25", false)] // .NET itself reads 105 and 925
    [InlineData("nl-NL", "1,234.50|7", "1234.5|7", false)]
    [InlineData("nl-NL", "0.750|1.234", "0.75|1.234", false)] // no thousand starts with 0
    [InlineData("nl-NL", "1.234|2.500", "1234|2500", true)]
    [InlineData("nl-NL", "1,000|10,250", "1|10.25", true)]
    [InlineData("nl-NL", "1.234.567|1", "1234567|1", false)]
    [InlineData("nl-NL", " 5 |-3|+2|,5", "5|-3|2|0.5", false)]
    [InlineData("fr-FR", "1.234|2.500", "1234|2500", true)] // thousands with a point, but the comma of Windows
    [InlineData("en-US", "1,234.5|10.5", "1234.5|10.5", false)]
    [InlineData("en-US", "1,234|2,500", "1234|2500", true)]
    [InlineData("en-US", "1.000|10.250", "1|10.25", true)]
    [InlineData("en-US", "12|7", "12|7", false)]
    [InlineData("en-US", "1.200,50|800|0,750", "1200.5|800|0.75", false)] // a Dutch file on an English Windows
    public void Reads_a_column_one_way(string culture, string texts, string expected, bool uncertain) => In(culture, () =>
    {
        var numbers = ChartNumbers.FromRecords(Column([.. texts.Split('|')]), "G", "none", ["V"], 0, scatter: false, out var report);
        Assert.Equal(expected.Split('|').Select(t => (double?)double.Parse(t, CultureInfo.InvariantCulture)), numbers.Series[0].Values);
        Assert.Equal(uncertain, report.Contains("can be read in two ways"));
    });

    [Theory]
    [InlineData("nl-NL", "1|2|secret|4", 1, 4)]
    [InlineData("nl-NL", "10,5|10.5|3", 1, 3)] // both ways in one column
    [InlineData("en-US", "10,5|0.750|1.234,5", 1, 3)]
    [InlineData("en-US", "€ 5|1e5|12.|--1|1 000", 5, 5)]
    public void Refuses_a_column_that_is_not_all_numbers(string culture, string texts, int wrong, int filled) => In(culture, () =>
        Assert.Equal($"{wrong} of {filled} values in V are not numbers.", Assert.Throws<ChartException>(() => From(Column([.. texts.Split('|')]))).Message));

    [Fact]
    public void Reads_what_a_database_gives()
    {
        Assert.Equal([1, 2, 3.5, 4.25, null, null, 6], From(Column(1, 2L, 3.5m, 4.25f, null, "  ", "6")).Series[0].Values);
        foreach (var strange in new object[] { true, double.NaN, float.PositiveInfinity, new DateTime(2026, 1, 1), Guid.NewGuid(), new byte[] { 1 }, TimeSpan.FromHours(1) })
            Assert.Equal("1 of 2 values in V are not numbers.", Assert.Throws<ChartException>(() => From(Column(1, strange))).Message);
        Assert.Contains("too large", Assert.Throws<ChartException>(() => From(Table(["G", "V"], ["a", double.MaxValue], ["a", double.MaxValue]), "sum")).Message);
    }

    // ---------------------------------------------------------------- groups

    static DataTable Sales() => Table(["City", "Amount", "Cost"], ["Utrecht", 10, 1], ["Breda", 5, null], [" Utrecht ", 20, 3], [null, 7, null], ["Breda", null, null], ["", 1, 2]);

    [Theory]
    [InlineData("sum", "Amount", 0, "Utrecht=30 Breda=5 -=8")]
    [InlineData("Average", "Amount", 0, "Utrecht=15 Breda=5 -=4")]
    [InlineData("count", "", 0, "Utrecht=2 Breda=2 -=2")]
    [InlineData("sum", "Amount,Cost", 0, "Utrecht=30/4 Breda=5/. -=8/2")] // nothing filled in is not 0
    [InlineData("sum", "amount", 2, "Utrecht=30 -=8")]
    [InlineData("none", "Amount", 0, "Utrecht=10 Breda=5 Utrecht=20 -=7 Breda=. -=1")]
    [InlineData("none", "Amount", 2, "Utrecht=20 Utrecht=10")]
    public void Calculates_per_group(string calculation, string values, int top, string expected) =>
        Assert.Equal(expected, Show(ChartNumbers.FromRecords(Sales(), "city", calculation, values.Split(',', StringSplitOptions.RemoveEmptyEntries), top, scatter: false, out _)));

    [Fact]
    public void Reports_counts_only()
    {
        ChartNumbers.FromRecords(Sales(), "City", "sum", ["Amount"], 2, scatter: false, out var report);
        Assert.Equal("The 2 largest of 3 groups from 6 rows. 1 rows have no Amount; those were not counted in.", report);
        var points = ChartNumbers.FromRecords(Table(["X", "Y"], [2.5, 1], [null, 9], [1, 4]), "X", "none", ["Y"], 0, scatter: true, out report);
        Assert.Equal([2.5, 1], points.X!);
        Assert.Equal("2 points from 3 rows. 1 rows have no X and were skipped.", report);
    }

    [Fact]
    public void Puts_numbers_and_dates_in_order() => In("nl-NL", () =>
    {
        string Labels(params object[] labels) => string.Join("|", From(Table(["G", "V"], [.. labels.Select(l => new[] { l, 1 })]), "count").Labels);
        Assert.Equal("9|10|2024", Labels("2024", "9", "10"));
        Assert.Equal("05-01-2026|01-02-2026", Labels(new DateTime(2026, 2, 1), new DateTime(2026, 1, 5)));
        Assert.Equal("5-1-2026|1-2-2026", Labels("1-2-2026", "5-1-2026"));
        Assert.Equal("11-12|1-5|6-10", Labels("11-12", "1-5", "6-10")); // ages, not dates
        Assert.Equal("Q2|Q1", Labels("Q2", "Q1"));
        Assert.Equal("2.5|10.5", Labels("10.5", "2.5"));
        Assert.Equal("9|10|-", Labels("10", "", "9"));
        Assert.Equal("10|x|9", Labels("10", "x", "9"));
        Assert.Equal("10|2,5", string.Join("|", Labels(10.00m, 10m, 2.5m).Split('|').Reverse())); // one group for 10 and 10.00
        Assert.Equal(2, Labels(new DateTime(2026, 1, 5, 14, 30, 0), new DateTime(2026, 1, 5, 14, 30, 45)).Split('|').Length);
    });

    [Fact]
    public void Scatter_keeps_the_numbers_apart_from_how_they_are_written() => In("nl-NL", () =>
    {
        var numbers = From(Table(["G", "V"], ["10,5", 1], ["2,5", 3]), scatter: true);
        Assert.Equal([10.5, 2.5], numbers.X!);
        numbers.Check(ChartKind.Scatter);
        Assert.Equal([2.5, 10.5], From(Table(["G", "V"], ["10,5", 1], ["2,5", 3]), "sum", scatter: true).X!);
    });

    [Fact]
    public void Refuses_what_a_chart_cannot_show()
    {
        static ChartNumbers Many(int count) => ChartNumbers.FromTable("| | a |\n" + string.Concat(Enumerable.Range(1, count).Select(i => $"| {i} | {i} |\n")));
        string Refusal(ChartNumbers numbers, ChartKind kind) => Assert.Throws<ChartException>(() => numbers.Check(kind)).Message;
        Many(50).Check(ChartKind.Column);
        Many(1000).Check(ChartKind.Scatter);
        Many(51).Check(ChartKind.Column, limit: false);
        Assert.StartsWith("51 groups are too many", Refusal(Many(51), ChartKind.Line));
        Assert.StartsWith("1001 points are too many", Refusal(Many(1001), ChartKind.Scatter));
        Assert.Contains("one series", Refusal(ChartNumbers.FromTable("| | a | b |\n| x | 1 | 2 |"), ChartKind.Pie));
        Assert.Contains("negative", Refusal(ChartNumbers.FromTable("| | a |\n| x | -1 |"), ChartKind.Doughnut));
        Assert.Contains("All values are 0", Refusal(ChartNumbers.FromTable("| | a |\n| x | 0 |"), ChartKind.Pie));
        Assert.Contains("no values", Refusal(ChartNumbers.FromTable("| | a |\n| x | |"), ChartKind.Column));
        Assert.Contains("needs numbers", Refusal(ChartNumbers.FromTable("| | a |\n| x | 1 |"), ChartKind.Scatter));
    }

    [Fact]
    public void Refuses_a_question_that_does_not_fit_the_data()
    {
        Assert.Contains("no column \"Nope\"", Assert.Throws<ChartException>(() => From(Sales(), "sum", "Amount", group: "Nope")).Message);
        Assert.Contains("no column \"Nope\"", Assert.Throws<ChartException>(() => From(Sales(), "sum", "Nope", group: "City")).Message);
        Assert.Contains("sum, count, average or none", Assert.Throws<ChartException>(() => From(Sales(), "median", "Amount", group: "City")).Message);
        Assert.Contains("Which column", Assert.Throws<ChartException>(() => ChartNumbers.FromRecords(Sales(), "City", "sum", [], 0, scatter: false, out _)).Message);
    }
}
