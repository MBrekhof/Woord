using System.Windows.Forms;
using DevExpress.XtraSpreadsheet;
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

        // A PDF or CSV is a copy: the window goes on with the workbook.
        foreach (var copy in new[] { "copy.pdf", "copy.csv" })
        {
            form.Save(() => { sheet.SaveDocument(Path.Combine(folder, copy)); return true; });
            Assert.True(File.Exists(Path.Combine(folder, copy)));
            Assert.Equal("a.xlsx - Woord", form.Text);
            sheet.Document.Worksheets[0]["A1"].Value = "after " + copy;
            Assert.True(form.Save());
            Assert.Equal("after " + copy, OnDisk(workbook));
        }
    }

    static string OnDisk(string path)
    {
        using var sheet = new SpreadsheetControl();
        sheet.LoadDocument(path);
        return sheet.Document.Worksheets[0]["A1"].Value.TextValue;
    }
}
