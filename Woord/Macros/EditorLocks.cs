using System.Runtime.CompilerServices;
using DevExpress.Utils;
using DevExpress.XtraRichEdit;
using DevExpress.XtraRichEdit.Internal;
using DevExpress.XtraRichEdit.Model;

namespace Woord.Macros;

/// <summary>
/// How deep the editor is in Begin...End calls. A macro that stops after BeginUpdateCharacters never gets to its End, and
/// that leaves the editor without undo and later crashing. The editor counts in three places: the control, the document
/// model and the undo history. IsUpdateLocked only shows the first.
/// </summary>
sealed class EditorLocks
{
    readonly RichEditControl editor;
    readonly int control, model, history;

    EditorLocks(RichEditControl editor)
    {
        this.editor = editor;
        (control, model, history) = (Control, Model.BatchUpdateHelper.SuspendUpdateCount, Model.History.TransactionLevel);
    }

    public static EditorLocks Of(RichEditControl editor) => new(editor);

    /// <summary>Another object after a run means that the whole document was replaced, and undo went with it.</summary>
    public static object HistoryOf(RichEditControl editor) => ModelOf(((IRichEditControl)editor).InnerControl).History;

    int Control => ((IBatchUpdateable)editor).BatchUpdateHelper.SuspendUpdateCount;
    DocumentModel Model => ModelOf(((IRichEditControl)editor).InnerControl); // looked up each time: loading may replace it

    /// <summary>The history comes last, because every End of the model also ends a step of the history.</summary>
    public void Restore()
    {
        while (Model.BatchUpdateHelper.SuspendUpdateCount > model) Model.EndUpdate();
        while (Control > control) editor.EndUpdate();
        while (Control < control) editor.BeginUpdate();
        while (Model.BatchUpdateHelper.SuspendUpdateCount < model) Model.BeginUpdate();
        while (Model.History.TransactionLevel > history) Model.History.EndTransaction();
        while (Model.History.TransactionLevel < history) Model.History.BeginTransaction();
    }

    // Internal to DevExpress, so check it at the next upgrade: the tests in MacroTests fail when it is gone.
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_DocumentModel")]
    internal static extern DocumentModel ModelOf(InnerRichEditDocumentServer server);
}
