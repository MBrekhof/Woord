using DevExpress.AIIntegration;
using DevExpress.AIIntegration.WinForms;
using DevExpress.Utils.Behaviors;
using DevExpress.Utils.Commands;
using DevExpress.XtraBars.Ribbon;
using DevExpress.XtraEditors;
using DevExpress.XtraSpreadsheet;
using DevExpress.XtraSpreadsheet.Commands;
using DevExpress.XtraSpreadsheet.Internal;
using DevExpress.XtraSpreadsheet.Services;
using Woord.Ai;
using DocumentFormat = DevExpress.Spreadsheet.DocumentFormat;

namespace Woord.Sheets;

/// <summary>The window for Excel files. It runs in a process of its own, so that neither window can take the other one down.</summary>
public sealed class SheetForm : RibbonForm
{
    static readonly string[] Extensions = [".xlsx", ".xlsm", ".xlsb", ".xls", ".xltx", ".xltm", ".xlt"];
    public static readonly string Patterns = string.Join(";", Extensions.Select(e => "*" + e)), Filter = "Excel files|" + Patterns;

    readonly SpreadsheetControl sheet = new() { Dock = DockStyle.Fill };
    readonly System.ComponentModel.Container components = new();

    public static bool IsSheet(string path) => Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    public SheetForm(string? path = null)
    {
        ClientSize = new Size(LogicalToDeviceUnits(1200), LogicalToDeviceUnits(800));
        StartPosition = FormStartPosition.CenterScreen;
        var ribbon = sheet.CreateRibbon();
        ribbon.SelectedPage = ribbon.Pages["Home"];
        Controls.Add(sheet);
        Controls.Add(new SpreadsheetFormulaBar { SpreadsheetControl = sheet, Dock = DockStyle.Top });
        Controls.Add(sheet.CreateRibbonStatusBar(ribbon));
        Controls.Add(ribbon);
        Ribbon = ribbon;

        // The model can be changed in another window at any time, so look it up for each question.
        AIExtensionsContainerDesktop.Default.RegisterChatClient(new AiClient(() => AppSettings.Load().AiProfile));
        var behaviors = new BehaviorManager(components);
        behaviors.Attach<ExplainFormulaBehavior>(sheet, _ => { });
        behaviors.Attach<SummarizeBehavior>(sheet, _ => { });
        behaviors.Attach<ExplainBehavior>(sheet, _ => { });
        behaviors.Attach<ProofreadBehavior>(sheet, _ => { });
        behaviors.Attach<TranslateBehavior>(sheet, b => b.Properties.Languages = Form1.Languages);

        sheet.ReplaceService<ISpreadsheetCommandFactoryService>(new CommandFactory(this, sheet.GetService<ISpreadsheetCommandFactoryService>()!));
        sheet.EncryptedFilePasswordCheckFailed += (_, e) =>
        {
            Tell("That is not the password of this file.");
            e.Handled = e.TryAgain = true; // asks again until it is right or cancelled
        };
        sheet.DocumentClosing += (_, e) => e.Cancel = !ConfirmClose();
        sheet.InvalidFormatException += (_, e) => BeginInvoke(() => Unreadable(e.SourceUri, e.Exception)); // after the control is done with it
        sheet.UnhandledException += (_, e) => { e.Handled = true; Tell(e.Exception.Message); };
        sheet.DocumentLoaded += (_, _) => ShowTitle();
        sheet.EmptyDocumentCreated += (_, _) => ShowTitle();
        sheet.ModifiedChanged += (_, _) => ShowTitle();
        ShowTitle();
        if (path != null) Shown += (_, _) => Open(path);
    }

    /// <summary>
    /// Another file gets a window of its own, as in Excel. Besides, the control clears the sheet before it asks for the password
    /// of an .xls, and after a cancel it goes on under the name of the file that was open, which Save would then empty.
    /// </summary>
    void ShowOpenDialog()
    {
        using var dialog = new XtraOpenFileDialog { Filter = Filter };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (sheet.Modified || !string.IsNullOrEmpty(sheet.Options.Save.CurrentFileName)) Program.OpenWindow(dialog.FileName);
        else Open(dialog.FileName);
    }

    void Open(string path)
    {
        try
        {
            sheet.LoadDocument(path); // a damaged file ends up in Unreadable, a password that is not given leaves the window empty
        }
        catch (Exception e) { Tell($"{Path.GetFileName(path)} could not be opened.\n\n{e.Message}"); }
    }

    /// <summary>The control keeps the name of a file it could not read, so Save would write an empty sheet over it.</summary>
    void Unreadable(string path, Exception problem)
    {
        sheet.CreateNewDocument();
        Tell($"{Path.GetFileName(path)} could not be opened. {(problem is SpreadsheetDecryptionException ? problem.Message : "It is damaged, or not an Excel file.")}");
    }

    void Tell(string problem) => XtraMessageBox.Show(this, problem, "Woord", MessageBoxButtons.OK, MessageBoxIcon.Error);

    void ShowTitle()
    {
        var file = Path.GetFileName(sheet.Options.Save.CurrentFileName);
        Text = $"{(string.IsNullOrEmpty(file) ? "New spreadsheet" : file)}{(sheet.Modified ? "*" : "")} - Woord";
    }

    /// <summary>Offers to save unsaved work. False means: keep the file open.</summary>
    bool ConfirmClose()
    {
        if (!sheet.Modified) return true;
        var answer = XtraMessageBox.Show(this, "Do you want to save your changes?", "Woord", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
        return answer == DialogResult.No || answer == DialogResult.Yes && SaveOrTell();
    }

    /// <summary>UnhandledException only sees what comes in through the sheet itself, not a click in the ribbon.</summary>
    bool SaveOrTell(Func<(string, DocumentFormat)?>? ask = null)
    {
        try { return Save(ask); }
        catch (Exception e)
        {
            Tell($"The file could not be saved.\n\n{e.Message}");
            return false;
        }
    }

    /// <summary>
    /// What the control does itself, except for two things. The old file stays until the new one is whole. And a PDF, CSV or text
    /// file, which holds only part of the workbook, is a copy: the control would go on with that file and call the workbook saved.
    /// </summary>
    internal bool Save(Func<(string Path, DocumentFormat Format)?>? ask = null)
    {
        if (!FinishTyping()) return false;
        var options = sheet.Options.Save;
        var current = (options.CurrentFileName, options.CurrentFormat);
        if (string.IsNullOrEmpty(options.CurrentFileName) || options.CurrentFormat == DocumentFormat.Undefined) ask ??= AskWhere; // new, or from a template
        if ((ask == null ? current : ask()) is not var (path, format)) return false;
        var workbook = false;
        try
        {
            Cursor.Current = Cursors.WaitCursor;
            // Before the export, because a workbook can have its own name in it: CELL("filename"), a page header, links to other files.
            (options.CurrentFileName, options.CurrentFormat) = (path, format);
            SafeFile.Write(path, stream => sheet.SaveDocument(stream, format));
            if (workbook = IsSheet(path)) sheet.Modified = false;
        }
        finally
        {
            Cursor.Current = Cursors.Default;
            if (!workbook) (options.CurrentFileName, options.CurrentFormat) = current;
            ShowTitle();
        }
        if (!workbook && sheet.Modified) XtraMessageBox.Show(this, $"{Path.GetFileName(path)} is a copy. The changes in the workbook itself have not been saved yet.", "Woord", MessageBoxButtons.OK, MessageBoxIcon.Information);
        return !sheet.Modified;
    }

    /// <summary>The Save As dialog of the control. Null when the user cancelled.</summary>
    (string, DocumentFormat)? AskWhere()
    {
        using var dialog = new DocumentExportHelper(((ISpreadsheetControl)sheet).InnerControl.DocumentModel);
        return dialog.InvokeExportDialog(this, sheet.GetService<IDocumentExportManagerService>()) is { } target ? (target.FileName, target.Exporter.Format) : null;
    }

    /// <summary>What is still being typed counts too. False when it is a formula with a mistake in it.</summary>
    bool FinishTyping()
    {
        sheet.CreateCommand(SpreadsheetCommandId.CommentCloseEditor).Execute();
        return !sheet.IsCellEditorActive || sheet.CloseCellEditor(CellEditorEnterValueMode.Default);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!e.Cancel) e.Cancel = !FinishTyping() || !ConfirmClose();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) components.Dispose();
        base.Dispose(disposing);
    }

    sealed class CommandFactory(SheetForm form, ISpreadsheetCommandFactoryService inner) : SpreadsheetCommandFactoryServiceWrapper(inner)
    {
        public override SpreadsheetCommand CreateCommand(SpreadsheetCommandId id) =>
            id == SpreadsheetCommandId.FileOpen ? new OpenCommand(form)
            : id == SpreadsheetCommandId.FileSave ? new SaveCommand(form)
            : id == SpreadsheetCommandId.FileSaveAs ? new SaveAsCommand(form)
            : base.CreateCommand(id);
    }

    sealed class OpenCommand(SheetForm form) : OpenDocumentCommand(form.sheet)
    {
        protected override void ExecuteCore(ICommandUIState state) => form.ShowOpenDialog();
    }

    sealed class SaveCommand(SheetForm form) : SaveDocumentCommand(form.sheet)
    {
        protected override void ExecuteCore() => form.SaveOrTell();
    }

    sealed class SaveAsCommand(SheetForm form) : SaveDocumentAsCommand(form.sheet)
    {
        protected override bool ExecuteCore(ICommandUIState state)
        {
            form.SaveOrTell(form.AskWhere);
            return false; // true would mark the workbook as saved, also when it was a copy
        }
    }
}
