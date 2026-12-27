using System.Windows.Forms;
using DevExpress.Spreadsheet;
using DevExpress.XtraSpreadsheet;
using DevExpress.XtraSpreadsheet.Internal;
using Woord.Sheets;

namespace Woord.Tests;

public class SheetFormTests
{
    /// <summary>One test, because a process can have only one of these windows. It is never shown.</summary>
    [Fact]
    public void Knows_what_is_saved()
    {
        Exception? failure = null;
        var folder = Directory.CreateTempSubdirectory("woord").FullName;
        var thread = new Thread(() =>
        {
            try { Check(folder); }
            catch (Exception e) { failure = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Directory.Delete(folder, true);
        if (failure != null) throw new Exception(failure.Message, failure);
    }

    static void Check(string folder)
    {
        using var form = new SheetForm();
        var sheet = form.Controls.OfType<SpreadsheetControl>().Single();
        var workbook = Path.Combine(folder, "a.xlsx");
        sheet.SaveDocument(workbook);

        sheet.Document.Worksheets[0]["A1"].Value = "new";
        Assert.True(sheet.Modified);
        Assert.True(form.Save()); // what closing the window waits for
        Assert.False(sheet.Modified);
        Assert.Equal("new", OnDisk(workbook));

        // A save that fails halfway, as on a full disk: the control has opened the file by then.
        void Fail(object? sender, EventArgs e) => throw new IOException("disk full");
        sheet.Document.Worksheets[0]["A1"].Value = "newer";
        sheet.BeforeExport += Fail;
        Assert.Equal("disk full", Assert.Throws<IOException>(() => form.Save()).Message);
        sheet.BeforeExport -= Fail;
        Assert.Equal("new", OnDisk(workbook));
        Assert.True(sheet.Modified);
        Assert.Equal("a.xlsx* - Woord", form.Text);
        Assert.Equal([workbook], Directory.GetFiles(folder)); // nothing left behind
        Assert.True(form.Save());
        Assert.Equal("newer", OnDisk(workbook));

        // A PDF or CSV is a copy: the window goes on with the workbook.
        var exporters = sheet.GetService<IDocumentExportManagerService>()!.GetExporters();
        foreach (var copy in new[] { "copy.pdf", "copy.csv" })
        {
            form.Save(() => (Path.Combine(folder, copy), exporters.Single(e => "copy." + e.Filter.Extensions[0] == copy).Format));
            Assert.True(File.Exists(Path.Combine(folder, copy)));
            Assert.Equal("a.xlsx - Woord", form.Text);
            sheet.Document.Worksheets[0]["A1"].Value = "after " + copy;
            Assert.True(form.Save());
            Assert.Equal("after " + copy, OnDisk(workbook));
        }

        // Every format in the Save As dialog takes a stream, and the workbook has its real name in the meantime.
        var during = "";
        sheet.BeforeExport += (_, _) => during = sheet.Options.Save.CurrentFileName;
        Assert.True(exporters.Count > 8);
        foreach (var (exporter, i) in exporters.Select((e, i) => (e, i)))
        {
            if (exporter.Filter.Extensions[0].StartsWith("htm")) continue; // the dialog leaves it out
            var file = Path.Combine(folder, $"as{i}.{exporter.Filter.Extensions[0]}");
            var before = sheet.Options.Save.CurrentFileName;
            Assert.True(form.Save(() => (file, exporter.Format)));
            Assert.True(new FileInfo(file).Length > 0, file);
            if (!file.EndsWith(".pdf")) Assert.Equal(file, during);
            Assert.Equal(SheetForm.IsSheet(file) ? file : before, sheet.Options.Save.CurrentFileName);
        }
        Assert.DoesNotContain(Directory.GetFiles(folder), f => Path.GetFileName(f).StartsWith('~'));

        // A workbook with a password stays protected: such a file is not a zip but an OLE file.
        sheet.Document.DocumentSettings.Encryption.Password = "secret";
        Assert.True(form.Save(() => (workbook, DocumentFormat.Xlsx)));
        Assert.Equal([0xD0, 0xCF, 0x11, 0xE0], File.ReadAllBytes(workbook)[..4]);
        sheet.Document.DocumentSettings.Encryption.Password = null;

        // A template is never written over: it has a name, but no format to save in.
        var template = Path.Combine(folder, "t.xltx");
        sheet.SaveDocument(template, DocumentFormat.Xltx);
        sheet.LoadDocument(template);
        Assert.Equal(DocumentFormat.Undefined, sheet.Options.Save.CurrentFormat);
    }

    static string OnDisk(string path)
    {
        using var sheet = new SpreadsheetControl();
        sheet.LoadDocument(path);
        return sheet.Document.Worksheets[0]["A1"].Value.TextValue;
    }
}
