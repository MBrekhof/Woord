using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using DevExpress.XtraEditors;
using DevExpress.XtraRichEdit;
using DevExpress.XtraRichEdit.API.Native;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Scripting;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Scripting;

namespace Woord.Macros;

/// <summary>Something wrong with a macro. Line 0 means that the line is not known.</summary>
public sealed record MacroProblem(int Line, string Message)
{
    public override string ToString() => Line > 0 ? $"Line {Line}: {Message}" : Message;
}

/// <param name="Replaced">The macro replaced the whole document, so undo cannot bring the old one back.</param>
/// <param name="Broken">The editor could not be repaired after the macro.</param>
public sealed record MacroResult(string Output, MacroProblem? Problem, bool Replaced, bool Broken);

/// <summary>What a macro can use by name, besides everything in .NET and DevExpress.</summary>
public sealed class MacroContext(RichEditControl editor, DataTable? records)
{
    readonly StringBuilder output = new();

    /// <summary>The open document.</summary>
    public Document Document => editor.Document;
    /// <summary>The editor the document is in.</summary>
    public RichEditControl Editor => editor;
    /// <summary>The mail merge data, or null when none has been chosen.</summary>
    public DataTable? Records => records;
    /// <summary>Shows a value in the macro window after the run.</summary>
    public void Print(object? value) => output.AppendLine(value?.ToString());

    internal string Output => output.ToString();
}

/// <summary>Compiles and runs C# macros. There is no sandbox: a macro can do everything the user can.</summary>
public static class Macro
{
    const int LongestLine = 1000;

    static readonly ScriptOptions Options = ScriptOptions.Default
        .WithReferences(new[]
        {
            typeof(Document), typeof(RichEditControl), typeof(DataTable), typeof(Form), typeof(Color), typeof(Bitmap), typeof(Enumerable), typeof(XtraMessageBox)
        }.Select(t => t.Assembly).Distinct())
        .WithImports("System", "System.Collections.Generic", "System.Data", "System.Drawing", "System.IO", "System.Linq", "System.Text",
            "System.Text.RegularExpressions", "System.Threading.Tasks", "System.Windows.Forms", "DevExpress.XtraRichEdit", "DevExpress.XtraRichEdit.API.Native")
        .WithLanguageVersion(LanguageVersion.Latest)
        .WithEmitDebugInformation(true) // for the line of an error
        .WithFileEncoding(Encoding.UTF8);

    static Script<object> Create(string code, string path) => CSharpScript.Create(code, Options.WithFilePath(path), typeof(MacroContext));

    /// <summary>
    /// What the compiler has to say. This runs nothing of the macro, unlike Script.Compile, which loads it and with that
    /// already runs a module initializer.
    /// </summary>
    public static IReadOnlyList<MacroProblem> Check(string code, string path) => Check(Create(code, path));

    static MacroProblem[] Check(Script script) =>
    [
        .. script.GetCompilation().GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d => new MacroProblem(d.Location.IsInSource ? d.Location.GetLineSpan().StartLinePosition.Line + 1 : 0, d.GetMessage())).OrderBy(p => p.Line)
    ];

    // ponytail: every run compiles again and leaves a small assembly in memory until the window closes.
    /// <summary>Only for a macro that the user wants to run now. The first time takes a few seconds.</summary>
    public static Task<(ScriptRunner<object>? Run, IReadOnlyList<MacroProblem> Problems)> Compile(string code, string path) =>
        Task.Run<(ScriptRunner<object>?, IReadOnlyList<MacroProblem>)>(() =>
        {
            var script = Create(code, path);
            var problems = Check(script);
            return problems.Length > 0 ? (null, problems) : (script.CreateDelegate(), problems);
        });

    /// <summary>Why the chat may not propose this code, although the compiler might accept it.</summary>
    public static string? Refusal(string code)
    {
        var root = (CompilationUnitSyntax)CSharpSyntaxTree.ParseText(code, new CSharpParseOptions(LanguageVersion.Latest, kind: SourceCodeKind.Script)).GetRoot();
        // These open files, also on another computer, while the macro is only being checked.
        if (root.GetReferenceDirectives().Count > 0 || root.GetLoadDirectives().Count > 0) return "#r and #load are not allowed.";
        // To the compiler some of these end a line, and with that a comment, while the code looks like one line.
        if (code.Any(c => c is not ('\t' or '\r' or '\n') && char.GetUnicodeCategory(c) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator))
            return "There are invisible characters in it. The user has to be able to read the macro.";
        return code.Split('\n', '\r').Any(l => l.Length > LongestLine) ? $"A line is longer than {LongestLine} characters. The user has to be able to read the macro." : null;
    }

    /// <summary>Runs on the thread of the editor. What the macro changes is one undo step, also when it stops halfway.</summary>
    public static async Task<MacroResult> Run(ScriptRunner<object> macro, string path, RichEditControl editor, DataTable? records)
    {
        var context = new MacroContext(editor, records);
        var history = EditorLocks.HistoryOf(editor);
        MacroProblem? problem = null;
        editor.Document.BeginUpdate();
        var locks = EditorLocks.Of(editor);
        try { await macro(context); }
        catch (Exception e) { problem = new(LineOf(e, path), e.Message); }
        if (editor.IsDisposed) return new(context.Output, problem ?? new(0, "The macro closed the document."), false, Broken: true);
        try
        {
            locks.Restore();
            editor.Document.EndUpdate();
        }
        catch (Exception e) { return new(context.Output, problem ?? new(0, e.Message), true, Broken: true); }
        return new(context.Output, problem, !ReferenceEquals(history, EditorLocks.HistoryOf(editor)), false);
    }

    static int LineOf(Exception e, string path) =>
        new StackTrace(e, true).GetFrames().FirstOrDefault(f => string.Equals(f.GetFileName(), path, StringComparison.OrdinalIgnoreCase))?.GetFileLineNumber() ?? 0;
}
