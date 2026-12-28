using System.Diagnostics;
using System.IO.Compression;
using System.Windows.Forms;
using DevExpress.Spreadsheet;
using DevExpress.XtraRichEdit;
using DevExpress.XtraSpreadsheet;
using Woord.Macros;
using Woord.Sheets;
using WordFormat = DevExpress.XtraRichEdit.DocumentFormat;

namespace Woord.Tests;

/// <summary>What is left of unsaved work after a crash. The windows run in a process of their own, because a process can have only one of each.</summary>
public sealed class AutosaveTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("woord-autosave").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Theory]
    [InlineData("word")]
    [InlineData("macro")]
    [InlineData("sheet")]
    [InlineData("recover")]
    [InlineData("data")] // not about copies: DataTests in the real window
    public async Task A_window_keeps_a_copy_of_unsaved_work(string window)
    {
        using var other = Process.Start(new ProcessStartInfo(Path.ChangeExtension(typeof(AutosaveTests).Assembly.Location, ".exe"), ["--autosave", window, folder]) { RedirectStandardError = true })!;
        var error = await other.StandardError.ReadToEndAsync();
        await other.WaitForExitAsync();
        Assert.True(other.ExitCode == 0, error);
    }

    /// <summary>What the test above starts.</summary>
    internal static void InWindow(string window, string folder)
    {
        AppSettings.DefaultPath = Path.Combine(folder, "settings.json");
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        using var guard = new System.Windows.Forms.Timer { Interval = 300 };
        guard.Tick += (_, _) =>
        {
            if (answering || Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Modal) is not { } box) return;
            Console.Error.WriteLine($"Nobody expected the question '{TextOf(box)}'\n{Environment.StackTrace}");
            Environment.Exit(1); // or the test would wait for an answer
        };
        guard.Start();
        if (window == "recover") { Recover(); return; }
        // Inside a message loop, as in Woord. With only DoEvents an await goes on in another thread, and so does the macro.
        using var start = new System.Windows.Forms.Timer { Interval = 1 };
        start.Tick += (_, _) =>
        {
            start.Stop();
            Assert.IsType<WindowsFormsSynchronizationContext>(SynchronizationContext.Current);
            if (window == "word") Word(folder);
            else if (window == "macro") Macro();
            else if (window == "data") DataTests.InForm1(folder);
            else Sheet(folder);
            Application.ExitThread();
        };
        start.Start();
        Application.Run();
    }

    static string[] Copies
    {
        get
        {
            Application.DoEvents(); // the controls post some of their events
            return Directory.Exists(RecoveryCopy.Folder) ? Directory.GetFiles(RecoveryCopy.Folder) : [];
        }
    }

    static void Look()
    {
        Application.DoEvents();
        autosave.Look();
    }

    static Autosave autosave = null!;
    static bool answering;

    /// <summary>The only copy there is, held by its window or left behind.</summary>
    static byte[] Copy()
    {
        var path = Assert.Single(Copies);
        return autosave.Copy?.Read() ?? File.ReadAllBytes(path);
    }

    static string TextOfCopy()
    {
        using var server = new RichEditDocumentServer();
        server.LoadDocument(Copy(), WordFormat.OpenXml);
        return server.Text.Trim();
    }

    static RecoveryCopy Left(byte[] bytes, string title, string extension)
    {
        RecoveryCopy.Create(bytes, title, extension).Dispose(); // the window was killed
        return RecoveryCopy.Claim(Assert.Single(Copies))!;
    }

    /// <summary>Answers every message that comes up, and returns what they said.</summary>
    internal static List<string> Answer(DialogResult answer, Action action)
    {
        List<string> said = [];
        Form? last = null;
        using var timer = new System.Windows.Forms.Timer { Interval = 50 };
        timer.Tick += (_, _) =>
        {
            if (Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Modal) is not { } box || box == last) return;
            last = box;
            said.Add(TextOf(box));
            box.Controls.OfType<DevExpress.XtraEditors.SimpleButton>().Single(b => b.DialogResult == answer).PerformClick();
        };
        timer.Start();
        answering = true;
        action();
        answering = false;
        return said;
    }

    /// <summary>The text is painted, not a label, so it comes from what the box was made with.</summary>
    static string TextOf(Form box)
    {
        const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly;
        for (var type = box.GetType(); type != null; type = type.BaseType)
            foreach (var field in type.GetFields(all))
                if (field.GetValue(box) is DevExpress.XtraEditors.XtraMessageBoxArgs args) return args.Text;
        return box.GetType().Name + " " + box.Text;
    }

    static void Word(string folder)
    {
        using var form = new Form1 { ShowInTaskbar = false, Opacity = 0 };
        form.Show();
        autosave = form.Autosave;
        var editor = form.Controls.OfType<RichEditControl>().Single();
        var options = editor.Options.DocumentSaveOptions;
        var status = form.Ribbon.Items.OfType<DevExpress.XtraBars.BarStaticItem>().Single(i => i.Name == "siStatus");
        var path = Path.Combine(folder, "letter.docx");
        using (var server = new RichEditDocumentServer { Text = "old" }) server.SaveDocument(path, WordFormat.OpenXml);
        editor.LoadDocument(path);
        Look();
        Assert.Empty(Copies);

        // A copy of what changed, and the document does not notice.
        editor.Document.AppendText(" new");
        var (revision, date) = (editor.Document.DocumentProperties.Revision, editor.Document.DocumentProperties.Modified);
        Look();
        Assert.Equal("", status.Caption);
        Assert.Equal("old new", TextOfCopy());
        Assert.StartsWith("letter~", Path.GetFileName(Copies[0]));
        Assert.Equal((revision, date), (editor.Document.DocumentProperties.Revision, editor.Document.DocumentProperties.Modified));
        Assert.True(editor.Modified);
        Assert.True(editor.CanUndo);
        Assert.Equal((path, WordFormat.OpenXml), (options.CurrentFileName, options.CurrentFormat));

        // No change, no new copy. A change of only the layout is a change.
        var before = Copies[0];
        Look();
        Assert.Equal(before, Copies[0]);
        editor.Document.Sections[0].Margins.Left = 500;
        Look();
        Assert.NotEqual(before, Copies[0]);

        // When it fails, the copy before it stays and the user can see it. Then it is tried again.
        void Fail(object? sender, EventArgs e) => throw new IOException("disk full");
        before = Copies[0];
        editor.Document.AppendText("er");
        editor.BeforeExport += Fail;
        Look();
        Assert.Equal(before, Assert.Single(Copies));
        Assert.Contains("disk full", status.Caption);
        editor.BeforeExport -= Fail;
        Look();
        Assert.Equal("old newer", TextOfCopy());
        Assert.Equal("", status.Caption);

        // Nothing is left once there is nothing unsaved.
        void Gone(Action action)
        {
            editor.Document.AppendText("!");
            Look();
            Assert.Single(Copies);
            action();
            Assert.Empty(Copies);
        }
        Gone(() => form.Save());
        Gone(() => editor.Undo());
        Gone(() => editor.LoadDocument(path));
        Gone(() => editor.CreateNewDocument());

        // A PDF is a copy, so the document is still not saved.
        editor.Document.AppendText("not in a file yet");
        Look();
        Assert.Contains("is a copy", Assert.Single(Answer(DialogResult.OK, () => Assert.False(form.SaveTo(Path.Combine(folder, "letter.pdf"), Form1.Pdf, saveAs: true)))));
        Assert.True(File.Exists(Path.Combine(folder, "letter.pdf")));
        Assert.True(editor.Modified);
        Assert.Equal("New document* - Woord", form.Text);
        Assert.Contains("not in a file yet", TextOfCopy());
        editor.CreateNewDocument();

        // With a name, the next Save goes to the document and not to the PDF.
        editor.LoadDocument(path);
        editor.Document.AppendText("after the pdf");
        Answer(DialogResult.OK, () => Assert.False(form.SaveTo(Path.Combine(folder, "second.pdf"), Form1.Pdf, saveAs: true)));
        Assert.True(form.Save());
        Assert.False(editor.Modified);
        Assert.Equal("%PDF"u8.ToArray(), File.ReadAllBytes(Path.Combine(folder, "second.pdf"))[..4]);
        editor.CreateNewDocument();
        editor.LoadDocument(path);
        Assert.Contains("after the pdf", editor.Text);
        editor.CreateNewDocument();

        // A document with a password has a copy with that password, and without it the copy is not lost.
        editor.Document.AppendText("hidden");
        editor.Document.Encryption.Password = "secret";
        Look();
        var locked = Copy();
        Assert.Equal([0xD0, 0xCF, 0x11, 0xE0], locked[..4]);
        editor.CreateNewDocument();
        var password = "";
        editor.EncryptedFilePasswordRequested += (_, e) => (e.Password, e.Handled) = (password, true);
        editor.EncryptedFilePasswordCheckFailed += (_, e) => (e.TryAgain, e.Handled) = (false, true);
        foreach (var wrong in new[] { "", "wrong" })
        {
            password = wrong;
            Assert.Contains("still in", Assert.Single(Answer(DialogResult.OK, () => form.OpenRecovered(Left(locked, "Hidden", ".docx")))));
            Look();
            Assert.Equal(locked, Copy());
            File.Delete(Copies[0]);
        }
        Assert.Contains("still in", Assert.Single(Answer(DialogResult.OK, () => form.OpenRecovered(Left([1, 2, 3, 4, 5], "Damaged", ".docx")))));
        Look();
        Assert.Equal([1, 2, 3, 4, 5], Copy());
        File.Delete(Copies[0]);
        password = "secret";
        form.OpenRecovered(Left(locked, "Hidden", ".docx"));
        Assert.Equal("hidden", editor.Text.Trim());

        // A document from a copy is not saved: it asks for a name, and keeps the copy until there is a newer one or it is saved.
        Assert.Equal(("Hidden (recovered)* - Woord", "", "Hidden.docx"), (form.Text, options.CurrentFileName, options.DefaultFileName));
        Assert.Single(Copies);
        editor.Document.Encryption.Password = "";
        editor.Document.AppendText(" more");
        Look();
        Assert.Contains("more", TextOfCopy());
        Assert.StartsWith("Hidden~", Path.GetFileName(Copies[0]));
        form.SaveTo(Path.Combine(folder, "again.docx"), WordFormat.OpenXml, saveAs: true);
        Assert.Empty(Copies);

        // The VBA macros of a document are in its copy, and still there after opening it.
        editor.CreateNewDocument();
        var vba = EditorLocks.ModelOf(((IRichEditControl)editor).InnerControl).VbaProjectContent;
        foreach (var name in new[] { "PROJECT", "VBA\\_VBA_PROJECT", "VBA\\dir" }) vba.Items.Add(new(name, [1, 2, 3, 4]));
        for (var round = 0; round < 2; round++)
        {
            editor.Document.AppendText("x");
            Look();
            Assert.EndsWith(".docm", Copies[0]);
            using (var zip = new ZipArchive(new MemoryStream(Copy()))) Assert.Contains(zip.Entries, e => e.Name == "vbaProject.bin");
            var bytes = Copy();
            editor.CreateNewDocument();
            form.OpenRecovered(Left(bytes, "Macros", ".docm"));
        }
        Assert.Equal("Macros.docm", options.DefaultFileName);

        // Windows wants to shut down, and another program stops it: the answer of that moment does not count for the next time.
        const int query = 0x11, end = 0x16;
        editor.Modified = false;
        Assert.Equal(1, SendMessage(form.Handle, query, 0, 0));
        SendMessage(form.Handle, end, 0, 0);
        editor.Document.AppendText("later");
        Look();
        // Now it does shut down, and closes the window although the user said Cancel.
        Answer(DialogResult.Cancel, () => Assert.Equal(0, SendMessage(form.Handle, query, 0, 0)));
        SendMessage(form.Handle, end, 1, 0);
        Assert.True(form.IsDisposed);
        Assert.Single(RecoveryCopy.Abandoned());
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern nint SendMessage(nint window, int message, nint w, nint l);

    static void Macro()
    {
        using var form = new Form1 { ShowInTaskbar = false, Opacity = 0 };
        form.Show();
        autosave = form.Autosave;
        var editor = form.Controls.OfType<RichEditControl>().Single();
        void Run(string code)
        {
            var run = form.RunMacro("test", code);
            while (!run.IsCompleted) Application.DoEvents();
            run.GetAwaiter().GetResult();
            Assert.IsType<WindowsFormsSynchronizationContext>(SynchronizationContext.Current);
            Assert.Empty(Application.OpenForms.OfType<MacroForm>()); // it opens when there is something wrong
        }
        Run("var x = 1;");
        Assert.Empty(Copies); // there was nothing to save, and there still is not

        editor.Document.AppendText("mine");
        Run($"if (System.IO.Directory.GetFiles(@\"{RecoveryCopy.Folder}\").Length != 1) throw new System.Exception(\"no copy\"); Document.AppendText(\" and more\");");
        Assert.Equal("mine", TextOfCopy());
        Look(); // what the macro did is not saved either
        Assert.Equal("mine and more", TextOfCopy());

        // A macro that replaces everything makes the document count as saved for a moment. The copy stays through that.
        var before = "";
        void Read(object? sender, EventArgs e) => before += TextOfCopy();
        editor.EmptyDocumentCreated += Read;
        Answer(DialogResult.No, () => Run("Editor.CreateNewDocument(); Document.AppendText(\"other\");"));
        editor.EmptyDocumentCreated -= Read;
        Assert.StartsWith("mine and more", before);
        Assert.Equal("mine and more", editor.Text.Trim());
        Look();
        Assert.Equal("mine and more", TextOfCopy());
        Answer(DialogResult.Yes, () => Run("Document.Text = \"other\";"));
        Look();
        Assert.Equal("other", TextOfCopy());

        // Going back in a document with a password does not ask for it.
        editor.Document.Encryption.Password = "secret";
        Assert.Contains("replaced", Assert.Single(Answer(DialogResult.No, () => Run("Editor.CreateNewDocument();"))));
        Assert.Equal(("other", "secret"), (editor.Text.Trim(), editor.Document.Encryption.Password));
        editor.Document.Encryption.Password = "";

        // After a macro that closes the editor, only the document from before it is left.
        Assert.Contains("could not repair", Assert.Single(Answer(DialogResult.OK, () => Run("Document.Text = \"wiped\"; Editor.Dispose();"))));
        Look();
        form.Close();
        Assert.Single(RecoveryCopy.Abandoned());
        Assert.Equal("other", TextOfCopy());
    }

    /// <summary>Started as Woord does it: the window exists before the message loop, and what the control has queued by then comes late.</summary>
    static void Recover()
    {
        using (var book = new SpreadsheetControl())
        {
            book.Document.Worksheets[0]["A1"].Value = "mine";
            RecoveryCopy.Create(book.SaveDocument(DevExpress.Spreadsheet.DocumentFormat.Xlsx), "Budget", ".xlsx").Dispose();
        }
        var path = Assert.Single(RecoveryCopy.Abandoned());
        using var form = new SheetForm(path, recover: true) { ShowInTaskbar = false, Opacity = 0 };
        using var later = new System.Windows.Forms.Timer { Interval = 3000 };
        later.Tick += (_, _) =>
        {
            later.Stop();
            Assert.Equal("Budget (recovered)* - Woord", form.Text);
            Assert.Equal("mine", form.Controls.OfType<SpreadsheetControl>().Single().Document.Worksheets[0]["A1"].Value.TextValue);
            Assert.True(File.Exists(path));
            Assert.Null(RecoveryCopy.Claim(path)); // held by the window
            Application.ExitThread();
        };
        form.Shown += (_, _) => later.Start();
        Application.Run(form);
    }

    static void Sheet(string folder)
    {
        using var form = new SheetForm { ShowInTaskbar = false, Opacity = 0 };
        autosave = form.Autosave;
        var sheet = form.Controls.OfType<SpreadsheetControl>().Single();
        form.Show();
        Look();
        Assert.Empty(Copies);

        string? InCopy(Func<IWorkbook, string?> read)
        {
            using var book = new SpreadsheetControl();
            book.LoadDocument(Copy(), DevExpress.Spreadsheet.DocumentFormat.Xlsx);
            return read(book.Document);
        }
        var path = Path.Combine(folder, "budget.xlsx");
        Assert.True(form.Save(() => (path, DevExpress.Spreadsheet.DocumentFormat.Xlsx)));
        var properties = sheet.Document.DocumentProperties;
        sheet.Document.Worksheets[0]["A1"].Value = "new";
        var date = properties.Modified;
        Look();
        Assert.Equal("new", InCopy(b => b.Worksheets[0]["A1"].Value.TextValue));
        Assert.StartsWith("budget~", Path.GetFileName(Copies[0]));
        Assert.Equal((date, true, path), (properties.Modified, sheet.Modified, sheet.Options.Save.CurrentFileName));

        // Adding a sheet raises no event, and typing in a cell goes on.
        sheet.Document.Worksheets.Add("Second");
        sheet.Document.Worksheets.ActiveWorksheet = sheet.Document.Worksheets[0];
        Assert.True(sheet.OpenCellEditor(CellEditorMode.Edit));
        Look();
        Assert.True(sheet.IsCellEditorActive);
        Assert.Equal("Second", InCopy(b => b.Worksheets[^1].Name));
        sheet.CloseCellEditor(CellEditorEnterValueMode.Cancel);

        // A workbook that is set to manual calculation is not calculated behind the back of the user.
        sheet.Document.DocumentSettings.Calculation.Mode = CalculationMode.Manual;
        sheet.Document.Worksheets[0]["B1"].Value = 1;
        sheet.Document.Worksheets[0]["B2"].Formula = "=B1+1";
        sheet.Document.Calculate();
        sheet.Document.Worksheets[0]["B1"].Value = 5;
        Look();
        Assert.Equal(2, sheet.Document.Worksheets[0]["B2"].Value.NumericValue);

        Assert.True(form.Save());
        Assert.Empty(Copies);
        sheet.Document.Worksheets[0]["A1"].Value = "newer";
        Look();
        Assert.Single(Copies);
        Answer(DialogResult.No, () => sheet.CreateCommand(DevExpress.XtraSpreadsheet.Commands.SpreadsheetCommandId.FileNew).Execute());
        Assert.Empty(Copies);

        // From a copy: no name, not saved. Without its password, or damaged, the copy stays.
        sheet.Document.Worksheets[0]["A1"].Value = "hidden";
        Look();
        var plain = Copy();
        sheet.Document.DocumentSettings.Encryption.Password = "secret";
        Look();
        var locked = Copy();
        Assert.Equal([0xD0, 0xCF, 0x11, 0xE0], locked[..4]);
        Assert.True(form.Save(() => (path, DevExpress.Spreadsheet.DocumentFormat.Xlsx)));
        sheet.CreateNewDocument();
        sheet.EncryptedFilePasswordRequest += (_, e) => (e.Password, e.Handled) = ("", true);
        sheet.EncryptedFilePasswordCheckFailed += (_, e) => e.TryAgain = false; // as a user who gives up
        foreach (var bytes in new[] { locked, plain[..(plain.Length / 2)] })
        {
            Assert.Contains("still in", string.Join("|", Answer(DialogResult.OK, () => form.OpenRecovered(Left(bytes, "Closed", ".xlsx")))));
            Application.DoEvents();
            Look();
            Assert.Equal(bytes, Copy());
            File.Delete(Copies[0]);
        }
        form.OpenRecovered(Left(plain, "Open", ".xlsx"));
        Application.DoEvents();
        Assert.Equal("hidden", sheet.Document.Worksheets[0]["A1"].Value.TextValue);
        Assert.Equal(("Open (recovered)* - Woord", ""), (form.Text, sheet.Options.Save.CurrentFileName));
        Look();
        Assert.StartsWith("Open~", Path.GetFileName(Assert.Single(Copies)));

        // Closing without saving is an answer.
        Answer(DialogResult.No, form.Close);
        Assert.Empty(Copies);
    }
}
