using System.ComponentModel;
using Microsoft.Extensions.AI;

namespace Woord.Macros;

/// <summary>
/// Lets the chat write a macro, but not save or run it: the model may have been misled by text in a document, so the user
/// decides after reading the code.
/// </summary>
public static class MacroTool
{
    const string Description = """
        Writes a macro for the user: a C# script (.csx, top-level statements) that Woord runs on the open document. Use it only when the user asks for a macro.
        The macro is shown to the user, who reads it and decides whether to run it. It is not saved or run by this tool.
        It can use: Document (DevExpress.XtraRichEdit.API.Native.Document), Editor (the RichEditControl), Records (a System.Data.DataTable with the
        mail merge data, or null) and Print(value). The usual namespaces of .NET, WinForms and DevExpress.XtraRichEdit are imported. await is allowed; #r and #load are not.
        Begin with a comment that says what the macro does. End every BeginUpdateCharacters and the like. Prefer changing ranges over setting Document.Text, which loses all formatting and undo.
        """;

    /// <param name="propose">Shows the macro to the user.</param>
    public static AIFunction Create(Func<string, string, CancellationToken, Task> propose)
    {
        async Task<string> WriteMacro([Description("A short name, used as the file name")] string name, [Description("The C# code")] string code, CancellationToken cancellation)
        {
            if ((MacroFiles.Problem(name) ?? Macro.Refusal(code)) is { } refusal) return "Error: " + refusal;
            var problems = await Task.Run(() => Macro.Check(code, MacroFiles.PathOf(name)), cancellation);
            if (problems.Count > 0) return "Error: the macro does not compile, so the user has not seen it. Correct it and try again.\n" + string.Join("\n", problems.Take(10));
            await propose(name, code.ReplaceLineEndings(), cancellation);
            return "The macro is ready for the user in the macro window. It has not been saved or run: the user does that there with Run.";
        }
        return AIFunctionFactory.Create(WriteMacro, "write_macro", Description);
    }
}
