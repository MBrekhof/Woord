using System.Data;
using System.Diagnostics;
using System.Windows.Forms;
using DevExpress.XtraRichEdit;
using DevExpress.XtraRichEdit.Commands;
using Woord.Macros;

namespace Woord.Tests;

public class MacroTests
{
    internal const string Path = @"C:\nowhere\Test.csx", Start = "One two.|Three.";

    /// <summary>Runs on a UI thread with a message loop: a macro may await.</summary>
    internal static void With(Func<RichEditControl, Task> test)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            using var form = new Form { ShowInTaskbar = false, Opacity = 0 };
            var editor = new RichEditControl { Dock = DockStyle.Fill };
            form.Controls.Add(editor);
            form.Shown += async (_, _) =>
            {
                try
                {
                    editor.Document.Text = Start.Replace("|", "\r\n");
                    editor.ClearUndo();
                    await test(editor);
                }
                catch (Exception e) { failure = e; }
                form.Close();
            };
            Application.Run(form);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) throw new Exception(failure.Message, failure);
    }

    internal static string Lines(RichEditControl editor) => editor.Document.Text.ReplaceLineEndings("|").TrimEnd('|');

    internal static async Task<MacroResult> Run(RichEditControl editor, string code, DataTable? records = null)
    {
        var (run, problems) = await Macro.Compile(code, Path);
        Assert.Empty(problems);
        return await Macro.Run(run!, Path, editor, records);
    }

    [Fact]
    public void Everything_a_macro_does_is_one_undo_step() => With(async editor =>
    {
        var records = new DataTable { Columns = { "Name" }, Rows = { "Ann" } };
        var result = await Run(editor, """
            Document document = Document; // the type and the property have the same name
            document.AppendText(" Four.");
            foreach (var paragraph in Document.Paragraphs.ToList())
            {
                var format = Document.BeginUpdateCharacters(paragraph.Range);
                format.ForeColor = Color.Red;
                Document.EndUpdateCharacters(format);
            }
            var header = Document.Sections[0].BeginUpdateHeader();
            header.InsertText(header.Range.Start, "Header");
            Document.Sections[0].EndUpdateHeader(header);
            await Task.Delay(50);
            Document.Selection = Document.Paragraphs[0].Range;
            new DevExpress.XtraRichEdit.Commands.ToggleFontBoldCommand(Editor).Execute();
            var bold = Document.BeginUpdateCharacters(Document.CreateRange(0, 1));
            Print(bold.Bold);
            Document.EndUpdateCharacters(bold);
            Document.Tables.Create(Document.Range.End, 2, 2);
            Print(Records.Rows[0]["Name"]);
            Print(null);
            Print(Document.Text.Contains("Four"));
            """, records);
        Assert.Equal((null, false, false), (result.Problem, result.Replaced, result.Broken));
        Assert.Equal("True|Ann||True", result.Output.ReplaceLineEndings("|").TrimEnd('|'));
        Assert.StartsWith(Start + " Four.", Lines(editor));
        editor.Undo();
        Assert.Equal(Start, Lines(editor));
        Assert.False(editor.CanUndo);
    });

    [Fact]
    public void An_error_names_its_line_and_keeps_what_was_done() => With(async editor =>
    {
        var result = await Run(editor, "Print(\"begin\");\r\nDocument.AppendText(\"x\");\r\n\r\nint Zero() => 0;\r\nvar a = 1 / Zero();\r\nDocument.AppendText(\"y\");");
        Assert.Equal(5, result.Problem!.Line);
        Assert.StartsWith("Line 5: ", result.Problem.ToString());
        Assert.Equal("begin", result.Output.Trim());
        Assert.Equal(Start + "x", Lines(editor));
        editor.Undo();
        Assert.Equal(Start, Lines(editor));
    });

    /// <summary>DevExpress counts its Begins in three places. When one stays behind, undo is gone and New crashes.</summary>
    [Theory]
    [InlineData("Document.BeginUpdateCharacters(Document.Range).Bold = true;")]
    [InlineData("Document.BeginUpdateParagraphs(Document.Range).SpacingAfter = 5;")]
    [InlineData("var h = Document.Sections[0].BeginUpdateHeader(); h.InsertText(h.Range.Start, \"x\");")]
    [InlineData("var p = Document.Selection.BeginUpdateDocument(); p.InsertText(p.Range.Start, \"x\");")]
    [InlineData("Document.BeginUpdate(); Document.AppendText(\"x\");")]
    [InlineData("Editor.BeginUpdate(); Document.AppendText(\"x\");")]
    [InlineData("Editor.BeginUpdate(); Document.BeginUpdate(); Document.BeginUpdateCharacters(Document.Range); Document.BeginUpdateParagraphs(Document.Range); Document.Sections[0].BeginUpdateFooter();")]
    [InlineData("Document.AppendText(\"x\"); Document.EndUpdate(); Document.EndUpdate(); Document.EndUpdate(); Document.AppendText(\"y\");")]
    [InlineData("Document.AppendText(\"x\"); Editor.Undo();")]
    [InlineData("Editor.LoadDocument(new MemoryStream(Encoding.UTF8.GetBytes(\"new\")), DocumentFormat.PlainText); Document.BeginUpdate();")]
    [InlineData("Editor.CreateNewDocument(); Document.AppendText(\"x\"); Document.BeginUpdateCharacters(Document.Range);")]
    public void The_editor_works_on_after_a_macro_that_breaks_off(string code) => With(async editor =>
    {
        var result = await Run(editor, code + "\nthrow new Exception(\"oops\");");
        Assert.Equal((new MacroProblem(2, "oops"), false), (result.Problem, result.Broken));
        Assert.False(editor.IsUpdateLocked);

        void Works()
        {
            editor.ClearUndo();
            var before = Lines(editor);
            editor.Document.AppendText("a");
            Assert.Equal(before + "a", Lines(editor));
            editor.Document.Selection = editor.Document.Paragraphs[0].Range;
            new ToggleFontBoldCommand(editor).Execute();
            editor.Undo();
            editor.Undo();
            Assert.Equal((before, false), (Lines(editor), editor.CanUndo));
            Assert.NotEmpty(editor.SaveDocument(DocumentFormat.OpenXml));
        }
        Works();
        editor.CreateNewDocument();
        Application.DoEvents();
        Works();
    });

    [Theory]
    [InlineData("Document.AppendText(\"x\");", false)]
    [InlineData("Document.RtfText = Document.RtfText.Replace(\"One\", \"1\");", true)]
    [InlineData("Document.Text = Document.Text.Replace(\"One\", \"1\");", true)]
    [InlineData("Document.HtmlText = \"<p>new</p>\";", true)]
    [InlineData("Editor.CreateNewDocument();", true)]
    [InlineData("Editor.LoadDocument(new MemoryStream(Encoding.UTF8.GetBytes(\"new\")), DocumentFormat.PlainText);", true)]
    public void Says_when_undo_cannot_bring_the_document_back(string code, bool replaced) => With(async editor =>
    {
        var result = await Run(editor, code);
        Assert.Equal((null, replaced), (result.Problem, result.Replaced));
        Assert.Equal(!replaced, editor.CanUndo);
        if (replaced) return;
        editor.Undo();
        Assert.Equal(Start, Lines(editor));
    });

    [Fact]
    public async Task Compile_errors_have_a_line()
    {
        const string code = "var a = 1;\r\nDocumnt.AppendText(\"a\");\r\nint b = \"x\";";
        Assert.Equal([2, 3], Macro.Check(code, Path).Select(p => p.Line));
        Assert.Contains("Documnt", Macro.Check(code, Path)[0].Message);
        var (run, problems) = await Macro.Compile(code, Path);
        Assert.Null(run);
        Assert.Equal(2, problems.Count);
    }

    /// <summary>The chat has its macros checked before anyone has read them.</summary>
    [Fact]
    public async Task Checking_runs_nothing()
    {
        const string code = """
            static class X
            {
                [System.Runtime.CompilerServices.ModuleInitializer]
                internal static void Go() => Environment.SetEnvironmentVariable("WOORD_MACRO_TEST", "ran");
            }
            """;
        Assert.Empty(Macro.Check(code, Path));
        Assert.Null(Environment.GetEnvironmentVariable("WOORD_MACRO_TEST"));
        await Macro.Compile(code, Path);
        Assert.Equal("ran", Environment.GetEnvironmentVariable("WOORD_MACRO_TEST")); // so this test would notice
    }

    [Theory]
    [InlineData("#r \"other.dll\"\nPrint(1);", true)]
    [InlineData("  #  r \"\\\\server\\share\\other.dll\"", true)]
    [InlineData("#load \"other.csx\"", true)]
    [InlineData("Print(1); // see\u2028Print(2);", true)]
    [InlineData("Print(\"\u202Eabc\");", true)]
    [InlineData("Print(\"#r\"); // #load\n#region x\r\n\tPrint(\"é中\");\n#endregion", false)]
    public void Refuses_what_the_user_cannot_judge(string code, bool refused) => Assert.Equal(refused, Macro.Refusal(code) != null);

    [Fact]
    public void Refuses_a_line_that_hides_code() => Assert.NotNull(Macro.Refusal("Print(1);" + new string(' ', 1000) + "Print(2);"));

    [Theory]
    [InlineData("Blue headings", true)]
    [InlineData("v1.2 (test)", true)]
    [InlineData("", false)]
    [InlineData("..", false)]
    [InlineData(@"..\Woord", false)]
    [InlineData("a/b", false)]
    [InlineData("a:b", false)]
    [InlineData("con", false)]
    [InlineData("COM1.x", false)]
    [InlineData("dot.", false)]
    [InlineData(" space", false)]
    public void Knows_which_names_are_files(string name, bool good) => Assert.Equal(good, MacroFiles.Problem(name) == null);
}

/// <summary>These share the folder of the settings, so they run one after the other.</summary>
[Collection("Settings folder")]
public sealed class MacroFolderTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("woord").FullName, before = AppSettings.DefaultPath;

    public MacroFolderTests() => AppSettings.DefaultPath = System.IO.Path.Combine(folder, "settings.json");

    public void Dispose()
    {
        AppSettings.DefaultPath = before;
        Directory.Delete(folder, true);
    }

    [Fact]
    public void Macros_are_files()
    {
        Assert.Empty(MacroFiles.Names());
        Assert.Null(MacroFiles.Read("b"));
        MacroFiles.Save("b", "Print(\"é\");\r\n");
        MacroFiles.Save("A", "1");
        MacroFiles.Save("A", "2");
        Assert.Equal(["A", "b"], MacroFiles.Names());
        Assert.Equal(("Print(\"é\");\r\n", "2"), (MacroFiles.Read("b"), MacroFiles.Read("A")));
        Assert.Throws<ArgumentException>(() => MacroFiles.Save(@"..\x", ""));
        Assert.Equal(2, Directory.GetFiles(MacroFiles.Folder).Length); // nothing temporary stays
    }

    /// <summary>The model gets to hear what is wrong; the user only gets to see what can run. Nothing is saved or run here.</summary>
    [Fact]
    public async Task The_chat_can_only_propose_a_macro()
    {
        List<(string Name, string Code)> proposed = [];
        var tool = MacroTool.Create((name, code, _) => { proposed.Add((name, code)); return Task.CompletedTask; });
        async Task<string> Write(string name, string code) => (await tool.InvokeAsync(new() { ["name"] = name, ["code"] = code }))!.ToString()!;

        Assert.StartsWith("Error: ", await Write(@"..\x", "Print(1);"));
        Assert.StartsWith("Error: ", await Write("x", "#r \"other.dll\""));
        Assert.Contains("Line 2: ", await Write("x", "Print(1);\nDocumnt.AppendText(1);"));
        Assert.Empty(proposed);
        Assert.Contains("not been saved or run", await Write("x", "// Ends the program\nEnvironment.Exit(1);"));
        Assert.Equal([("x", "// Ends the program\r\nEnvironment.Exit(1);")], proposed);
        Assert.Empty(MacroFiles.Names());
    }

    [Fact]
    public void A_copy_is_offered_once_its_window_is_gone()
    {
        Assert.Empty(RecoveryCopy.Abandoned());
        var copy = RecoveryCopy.Create([1, 2, 3], "Letter: \"one\"~x", ".docx");
        Assert.Empty(RecoveryCopy.Abandoned());
        copy.Dispose(); // the window was killed
        var path = Assert.Single(RecoveryCopy.Abandoned());

        using (var claimed = RecoveryCopy.Claim(path)!)
        {
            Assert.Null(RecoveryCopy.Claim(path)); // another window was first
            Assert.Empty(RecoveryCopy.Abandoned());
            Assert.Equal([1, 2, 3], claimed.Read());
            Assert.Equal("Letter_ _one_~x", claimed.Title);
            Assert.InRange(claimed.Time, DateTime.Now.AddMinutes(-1), DateTime.Now.AddMinutes(1));
        }
        Assert.Single(RecoveryCopy.Abandoned()); // the user wants to be asked again
        RecoveryCopy.Claim(path)!.Delete();
        Assert.Empty(Directory.GetFiles(RecoveryCopy.Folder));
        Assert.Null(RecoveryCopy.Claim(path));
    }

    /// <summary>Other windows look for abandoned copies whenever they start.</summary>
    [Fact]
    public async Task A_copy_in_the_making_is_never_taken_for_an_abandoned_one()
    {
        Directory.CreateDirectory(RecoveryCopy.Folder);
        using var stop = new CancellationTokenSource();
        var others = Enumerable.Range(0, 3).Select(_ => Task.Run(() =>
        {
            var found = 0;
            while (!stop.IsCancellationRequested) found += RecoveryCopy.Abandoned().Length;
            return found;
        })).ToArray();
        try
        {
            for (var i = 0; i < 100; i++)
            {
                var copy = RecoveryCopy.Create([1, 2, 3], "Letter", ".xlsx");
                Assert.Equal([1, 2, 3], copy.Read());
                copy.Delete();
            }
        }
        finally { stop.Cancel(); }
        Assert.Equal(0, (await Task.WhenAll(others)).Sum());
    }

    /// <summary>The user must be able to trust that Run runs what they have just read.</summary>
    [Fact]
    public void The_chat_does_not_change_an_open_macro_window()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var window = new MacroForm((_, _) => throw new InvalidOperationException("Nobody pressed Run")) { Opacity = 0 };
                static IEnumerable<Control> All(Control c) => c.Controls.Cast<Control>().SelectMany(x => All(x).Prepend(x));
                window.Propose("First", "Print(1);");
                window.Show();
                window.Propose("Second", "Print(2);");
                Assert.Equal("Print(1);", All(window).OfType<CodeEditor>().Single().Code);
                Assert.Equal("First* - Macro", window.Text);
                Assert.All(All(window).OfType<DevExpress.XtraEditors.SimpleButton>().Where(b => b.Text != "Show"), b => Assert.False(b.Enabled)); // the code is not on the screen yet
                window.Running = true;
                window.Close();
                Assert.False(window.IsDisposed);
                Assert.Empty(MacroFiles.Names());
            }
            catch (Exception e) { failure = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) throw new Exception(failure.Message, failure);
    }

    [Fact]
    public void Half_and_empty_copies_are_cleaned_up()
    {
        Directory.CreateDirectory(RecoveryCopy.Folder);
        File.WriteAllBytes(System.IO.Path.Combine(RecoveryCopy.Folder, "a~1.docx"), []);
        File.WriteAllBytes(System.IO.Path.Combine(RecoveryCopy.Folder, "b~2.part"), [1]);
        Assert.Empty(RecoveryCopy.Abandoned());
        Assert.Empty(Directory.GetFiles(RecoveryCopy.Folder));
    }

    [Fact]
    public void Every_kind_of_copy_is_offered_and_other_files_stay()
    {
        Directory.CreateDirectory(RecoveryCopy.Folder);
        var other = System.IO.Path.Combine(RecoveryCopy.Folder, "later version.lock");
        File.WriteAllBytes(other, []);
        foreach (var extension in new[] { ".docx", ".docm", ".xlsx", ".xlsm" }) RecoveryCopy.Create([1], "a", extension).Dispose();
        var copies = RecoveryCopy.Abandoned().Select(p => RecoveryCopy.Claim(p)!).ToArray();
        Assert.Equal([".docm", ".docx", ".xlsm", ".xlsx"], copies.Select(c => c.Extension).Order());
        Assert.All(copies, c => Assert.Equal(c.Extension.StartsWith(".xls"), c.IsSheet));
        foreach (var copy in copies) copy.Delete();
        Assert.Equal([other], Directory.GetFiles(RecoveryCopy.Folder));
        File.Delete(other);
    }

    /// <summary>One fits in this window, the others get one of their own. Cancel keeps that copy and the rest.</summary>
    [Fact]
    public void Each_copy_gets_its_own_answer()
    {
        RecoveryCopy[] Left(params string[] titles) => [.. titles.Select(t => RecoveryCopy.Create([1], t, t.StartsWith('s') ? ".xlsx" : ".docx"))];
        static string Titles(IEnumerable<RecoveryCopy> copies) => string.Join(" ", copies.Select(c => c.Title));
        (string Here, string Elsewhere) Answers(RecoveryCopy[] left, params DialogResult[] answers)
        {
            var (here, elsewhere) = Autosave.Choose(left, c => !c.IsSheet, (_, number) =>
            {
                Assert.Empty(RecoveryCopy.Abandoned()); // held, so another window does not ask the same
                return answers[number - 1];
            });
            var result = (here?.Title ?? "", Titles(elsewhere));
            here?.Delete();
            foreach (var copy in elsewhere) copy.Delete();
            return result;
        }
        Assert.Equal(("d1", "s1 d2"), Answers(Left("s1", "d1", "d2"), DialogResult.Yes, DialogResult.Yes, DialogResult.Yes));
        Assert.Empty(Directory.GetFiles(RecoveryCopy.Folder));
        Assert.Equal(("", ""), Answers(Left("d1", "s1"), DialogResult.No, DialogResult.No));
        Assert.Empty(Directory.GetFiles(RecoveryCopy.Folder));
        Assert.Equal(("d1", ""), Answers(Left("d1", "d2", "s1"), DialogResult.Yes, DialogResult.Cancel));
        Assert.Equal(["d2", "s1"], RecoveryCopy.Abandoned().Select(p => System.IO.Path.GetFileName(p)[..2]).Order());
        foreach (var path in RecoveryCopy.Abandoned()) File.Delete(path);
    }

    [Fact]
    public void A_killed_process_leaves_a_whole_copy()
    {
        using var other = Process.Start(new ProcessStartInfo(System.IO.Path.ChangeExtension(typeof(MacroTests).Assembly.Location, ".exe"), ["--hold-copy", AppSettings.DefaultPath]) { RedirectStandardOutput = true })!;
        Assert.Equal("held", other.StandardOutput.ReadLine());
        Assert.Empty(RecoveryCopy.Abandoned());
        other.Kill();
        other.WaitForExit();
        using var copy = RecoveryCopy.Claim(Assert.Single(RecoveryCopy.Abandoned()))!;
        Assert.Equal(100000, copy.Read().Count(b => b == 7));
    }
}
