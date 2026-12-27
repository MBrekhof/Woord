using System.Data;
using System.Diagnostics;
using DevExpress.Office.Services;
using DevExpress.Spreadsheet;
using DevExpress.XtraRichEdit;
using DevExpress.XtraRichEdit.API.Native;
using DevExpress.XtraSpreadsheet.Services;
using Woord.MailMerge;
using Chart = DevExpress.Spreadsheet.Charts.ChartObject;
using DocumentFormat = DevExpress.XtraRichEdit.DocumentFormat;

namespace Woord.Tests;

/// <summary>Without charts switched on, DevExpress drops them from a document as it opens, without a word.</summary>
public sealed class ChartTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("woord-chart").FullName;

    static ChartTests() => OfficeCharts.Instance.ActivateWinFormsCharts();

    public void Dispose() => Directory.Delete(folder, recursive: true);

    static byte[] Letter()
    {
        using var server = new RichEditDocumentServer();
        var document = server.Document;
        document.AppendText("Dear ");
        document.Fields.Create(document.Range.End, "MERGEFIELD Name");
        document.AppendText("\r\n");
        var shape = document.Shapes.InsertChart(document.Range.End, ChartType.ColumnClustered);
        shape.TextWrapping = TextWrappingType.InLineWithText;
        var sheet = (Worksheet)shape.ChartFormat.Worksheet;
        sheet["A2"].Value = "Q1";
        sheet["A3"].Value = "Q2";
        sheet["B1"].Value = "Revenue";
        sheet["B2"].Value = 10;
        sheet["B3"].Value = 14;
        ((Chart)shape.ChartFormat.Chart).SelectData(sheet["A1:B3"]);
        return server.SaveDocument(DocumentFormat.OpenXml);
    }

    /// <summary>The second value of every chart in the file, read from the data that travels along with it.</summary>
    static double[] Charts(string path)
    {
        using var server = new RichEditDocumentServer();
        server.LoadDocument(path);
        return [.. server.Document.Shapes.Where(s => s.ChartFormat != null).Select(s =>
        {
            Assert.Single(((Chart)s.ChartFormat.Chart).Series);
            return ((Worksheet)s.ChartFormat.Worksheet)["B3"].Value.NumericValue;
        })];
    }

    /// <summary>In a process of its own: here the charts are on already, and this is about Woord doing that.</summary>
    [Fact]
    public void Opening_and_saving_keeps_a_chart()
    {
        var (path, saved) = (Path.Combine(folder, "chart.docx"), Path.Combine(folder, "saved.docx"));
        File.WriteAllBytes(path, Letter());
        using var other = Process.Start(new ProcessStartInfo(Path.ChangeExtension(typeof(ChartTests).Assembly.Location, ".exe"), ["--resave", path, saved]) { RedirectStandardError = true })!;
        var error = other.StandardError.ReadToEnd();
        other.WaitForExit();
        Assert.True(other.ExitCode == 0, error);
        Assert.Equal([14], Charts(saved));
    }

    [Fact]
    public void Every_merged_letter_gets_the_chart()
    {
        var people = new DataTable();
        people.Columns.Add("Name");
        people.Rows.Add("Anna");
        people.Rows.Add("Bob");
        MergeOutput.OneFile(Letter(), people, Path.Combine(folder, "all.docx"));
        Assert.Equal([14, 14], Charts(Path.Combine(folder, "all.docx")));

        // The merge runs on a worker thread, as here; drawing the chart has to work there too.
        MergeOutput.FilePerRecord(Letter(), people, folder, "{Name}", ".pdf");
        using var pdf = File.OpenRead(Path.Combine(folder, "Bob.pdf"));
        using var read = new RichEditDocumentServer();
        read.LoadDocument(Pdf.PdfToDocumentConverter.Convert(pdf).Docx, DocumentFormat.OpenXml);
        Assert.Contains("Dear Bob", read.Text);
        Assert.Contains("Q2", read.Text);
    }
}
