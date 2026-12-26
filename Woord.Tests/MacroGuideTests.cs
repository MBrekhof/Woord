using System.Data;
using System.Drawing;
using System.Text.RegularExpressions;
using DevExpress.XtraRichEdit;
using DevExpress.XtraRichEdit.API.Native;
using Woord.Macros;

namespace Woord.Tests;

/// <summary>Runs the examples of docs/macros.md, so that the guide does not promise what no longer works.</summary>
public class MacroGuideTests
{
    static readonly string Guide = File.ReadAllText(Path.Combine(Root(AppContext.BaseDirectory), "docs", "macros.md")).ReplaceLineEndings("\n");

    static string Root(string folder) => File.Exists(Path.Combine(folder, "Woord.slnx")) ? folder : Root(Path.GetDirectoryName(folder)!);

    static Dictionary<string, string> Examples => Regex.Matches(Guide, "### ([^\n]+)\n\n```csharp\n(.+?)```", RegexOptions.Singleline).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);

    static Color Colour(Document document, DocumentRange range, bool back = false)
    {
        var format = document.BeginUpdateCharacters(range);
        try { return (back ? format.BackColor : format.ForeColor) ?? Color.Empty; }
        finally { document.EndUpdateCharacters(format); }
    }

    /// <summary>What each example should do with a document of a heading and two paragraphs.</summary>
    static readonly Dictionary<string, Action<RichEditControl, string>> Expected = new()
    {
        ["Give all headings the same colour"] = (editor, output) =>
        {
            Assert.Equal("1 headings changed", output);
            Assert.Equal(Color.SteelBlue.ToArgb(), Colour(editor.Document, editor.Document.Paragraphs[0].Range).ToArgb());
            Assert.NotEqual(Color.SteelBlue.ToArgb(), Colour(editor.Document, editor.Document.Paragraphs[1].Range).ToArgb());
        },
        ["Tidy up spaces"] = (editor, output) =>
        {
            Assert.Equal("2 places changed", output);
            Assert.Contains("This is a draft, not final.", MacroTests.Lines(editor));
        },
        ["Mark words"] = (editor, output) =>
        {
            Assert.Equal("draft: 1|confidential: 0|to do: 1", output);
            Assert.Equal(Color.Yellow.ToArgb(), Colour(editor.Document, editor.Document.FindAll("to do", SearchOptions.None)[0], back: true).ToArgb());
        },
        ["Count words and find long sentences"] = (_, output) =>
        {
            Assert.StartsWith("42 words in 3 paragraphs|31 words: One two ", output);
            Assert.Equal(2, output.Split('|').Length);
        },
        ["Capitals for the selection"] = (editor, _) => Assert.StartsWith("PLAN|This", MacroTests.Lines(editor)),
        ["Page numbers in the footer"] = (editor, _) =>
        {
            var footer = editor.Document.Sections[0].BeginUpdateFooter();
            var (alignment, codes) = (footer.Paragraphs[0].Alignment, footer.Fields.Select(f => footer.GetText(f.CodeRange).Trim()).ToArray());
            editor.Document.Sections[0].EndUpdateFooter(footer); // before any Assert: the editor hangs on an open footer
            Assert.Equal(ParagraphAlignment.Center, alignment);
            Assert.Equal(["PAGE", "NUMPAGES"], codes);
        },
        ["A table of the mail merge data"] = (editor, _) =>
        {
            var table = Assert.Single(editor.Document.Tables);
            Assert.Equal(["Name", "City", "Ann", "Delft", "Bob", "Ghent"], table.Rows.SelectMany(r => r.Cells).Select(c => editor.Document.GetText(c.ContentRange).Trim()));
        },
        ["Fill in a template"] = (_, _) => { }, // asks the user, so it is only compiled
        ["Save a PDF with the date beside the document"] = (_, output) => Assert.Equal("Save the document first.", output)
    };

    public static TheoryData<string> Names => [.. Examples.Keys.Union(Expected.Keys)];

    [Theory]
    [MemberData(nameof(Names))]
    public void The_examples_work(string name) => MacroTests.With(async editor =>
    {
        editor.Document.Text = "Plan\r\nThis is  a draft , not final. Two things to do.\r\n"
            + "One two three four five six seven eight nine ten one two three four five six seven eight nine ten one two three four five six seven eight nine ten end.";
        editor.Document.Paragraphs[0].OutlineLevel = 1;
        editor.Document.Selection = editor.Document.CreateRange(0, 4);
        editor.ClearUndo();
        var before = MacroTests.Lines(editor);
        var records = new DataTable { Columns = { "Name", "City" }, Rows = { { "Ann", "Delft" }, { "Bob", "Ghent" } } };

        var code = Examples[name];
        Assert.Empty(Macro.Check(code, MacroTests.Path));
        Assert.Null(Macro.Refusal(code));
        if (code.Contains("InputBox")) return;
        var result = await MacroTests.Run(editor, code, records);
        Assert.Equal((null, false, false), (result.Problem, result.Replaced, result.Broken));
        Expected[name](editor, result.Output.ReplaceLineEndings("|").TrimEnd('|'));

        editor.Undo();
        Assert.Equal((before, false), (MacroTests.Lines(editor), editor.CanUndo));
    });

    [Fact]
    public void An_example_that_saves_a_PDF_does() => MacroTests.With(async editor =>
    {
        var folder = Directory.CreateTempSubdirectory("woord").FullName;
        try
        {
            editor.SaveDocument(Path.Combine(folder, "Letter.docx"), DocumentFormat.OpenXml);
            var code = Examples["Save a PDF with the date beside the document"];
            Assert.StartsWith("Saved ", (await MacroTests.Run(editor, code)).Output);
            Assert.True(new FileInfo(Path.Combine(folder, $"Letter {DateTime.Today:yyyy-MM-dd}.pdf")).Length > 500);
            Assert.Contains("is already there", (await MacroTests.Run(editor, code)).Output);
        }
        finally { Directory.Delete(folder, true); }
    });
}
