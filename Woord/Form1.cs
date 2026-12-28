using System.IO.Compression;
using System.Runtime.CompilerServices;
using DevExpress.Office.Internal;
using DevExpress.Office.Services;
using DevExpress.XtraBars;
using DevExpress.XtraBars.Ribbon;
using DevExpress.XtraEditors;
using DevExpress.XtraRichEdit;
using DevExpress.XtraRichEdit.Commands;
using DevExpress.XtraRichEdit.Internal;
using DevExpress.XtraRichEdit.Model;
using DevExpress.XtraRichEdit.Services;
using DevExpress.XtraSpreadsheet.Services;
using Woord.Macros;
using Woord.Pdf;
using Woord.Sheets;

namespace Woord
{
    public partial class Form1 : RibbonForm
    {
        static readonly string OpenFilter = "All documents|*.docx;*.doc;*.docm;*.dotx;*.dotm;*.dot;*.rtf;*.odt;*.txt;*.htm;*.html;*.mht;*.epub;*.xml;*.pdf;" + SheetForm.Patterns
            + "|Word documents|*.docx;*.doc;*.docm;*.dotx;*.dotm;*.dot|PDF, converted to an editable document|*.pdf|"
            + SheetForm.Filter + "|All files|*.*";

        AppSettings settings = AppSettings.Load();
        CancellationTokenSource? busy;
        string? title;
        internal readonly Autosave Autosave;

        public Form1()
        {
            // Before there is an editor. Without this it drops the charts of a document as it opens, and saving then loses them.
            OfficeCharts.Instance.ActivateWinFormsCharts();
            InitializeComponent();
            InitializeRibbon();
            InitializeMailMerge();
            InitializeAi();
            InitializeMacros();
            InitializeData();
            InitializePhotos();
            Autosave = new(this, siStatus, () => richEditControl.Modified, TakeSnapshot, seesChanges: true);
            InitializeRichEditControl();
            ribbonControl.SelectedPage = homeRibbonPage1;
        }

        void InitializeRibbon()
        {
            var export = new BarButtonItem(ribbonControl.Manager, "Export to PDF")
            {
                Hint = "Save a copy of this document as PDF",
                RibbonStyle = RibbonItemStyles.Large
            };
            export.ImageOptions.ImageUri.Uri = "export/exporttopdf;Svg";
            export.ItemClick += (_, _) => ExportToPdf();
            commonRibbonPageGroup1.ItemLinks.Insert(6, export); // after Save As
            var sheet = Button("New Spreadsheet", "export/exporttoxlsx;Svg", "Open an empty Excel file in a window of its own", () => Program.OpenWindow(Program.NewSheet));
            commonRibbonPageGroup1.ItemLinks.Insert(3, sheet); // after New

            siStatus.Caption = settings.Problem ?? "";
            siInfo.Visibility = BarItemVisibility.Never;
            cancelItem.ItemClick += (_, _) => busy?.Cancel();
            ribbonStatusBar.ItemLinks.Add(cancelItem);
        }

        readonly BarButtonItem cancelItem = new() { Caption = "Cancel", Visibility = BarItemVisibility.Never };

        void InitializeRichEditControl()
        {
            // The built-in Open command would load a PDF as garbage text, so every way to open a file goes through OpenFile. The
            // built-in Save empties the file before it writes, so every way to save goes through Save.
            richEditControl.ReplaceService<IRichEditCommandFactoryService>(
                new CommandFactory(this, richEditControl.GetService<IRichEditCommandFactoryService>()!));
            richEditControl.DocumentClosing += (_, e) => e.Cancel = !ConfirmClose();
            richEditControl.DocumentLoaded += (_, _) => { chat?.Stop(); RefreshRecord(); ShowTitle(title); };
            var save = richEditControl.Options.DocumentSaveOptions;
            var newName = save.DefaultFileName;
            richEditControl.EmptyDocumentCreated += (_, _) => { chat?.Stop(); siStatus.Caption = ""; save.DefaultFileName = newName; ShowTitle(null); };
            richEditControl.ModifiedChanged += (_, _) => { ShowTitle(title); Autosave.Changed(); };
            richEditControl.ContentChanged += (_, _) => Autosave.Changed();
            save.Changed += (_, e) => { if (e.Name == nameof(save.CurrentFileName)) ShowTitle(title); }; // Save As
            ShowTitle(null);

            // Double-click / "Open with" passes the file as the first argument.
            var args = Environment.GetCommandLineArgs();
            Shown += (_, _) =>
            {
                if (args is [_, Program.Recover, var copy]) OpenRecovered(RecoveryCopy.Claim(copy));
                else
                {
                    var file = args.Length > 1 && File.Exists(args[1]);
                    Autosave.Offer(this, file ? null : OpenRecovered, sheet: false); // first, because a PDF may ask for a password
                    if (file) OpenFile(args[1]);
                }
                Autosave.Start();
            };
        }

        const string Recovered = " (recovered)";

        /// <summary>The document as it is, for a copy. A normal save would count as a revision, and the format docx loses the VBA macros.</summary>
        Snapshot TakeSnapshot()
        {
            var model = EditorLocks.ModelOf(((IRichEditControl)richEditControl).InnerControl);
            var file = richEditControl.Options.DocumentSaveOptions.CurrentFileName;
            var macros = !model.VbaProjectContent.IsEmpty;
            using var stream = new MemoryStream();
            SaveDocumentCore(null, model, stream, macros ? DocumentFormat.Docm : DocumentFormat.OpenXml, "");
            return new(stream.ToArray(), string.IsNullOrEmpty(file) ? title?.Replace(Recovered, "") ?? "New document" : Path.GetFileNameWithoutExtension(file), macros ? ".docm" : ".docx");
        }

        static DocumentFormat FormatOf(string extension) => extension == ".docm" ? DocumentFormat.Docm : DocumentFormat.OpenXml;

        /// <summary>
        /// Opens what TakeSnapshot made. The editor does not say that it could not read a file, or that no password was given: it goes on
        /// with an empty document. The copy would then be replaced by nothing.
        /// </summary>
        bool LoadCopy(byte[] bytes, string extension)
        {
            var locked = bytes is [0xD0, 0xCF, 0x11, 0xE0, ..]; // a document with a password is not a zip
            if (!locked) using (new ZipArchive(new MemoryStream(bytes))) { } // throws when it is not whole
            return richEditControl.LoadDocument(bytes, FormatOf(extension)) && (!locked || !string.IsNullOrEmpty(richEditControl.Document.Encryption.Password));
        }

        internal void OpenRecovered(RecoveryCopy? copy)
        {
            if (copy == null)
            {
                XtraMessageBox.Show(this, "That copy is already open in another window, or it is gone.", "Woord", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            var problem = "It is damaged, or its password was not given.";
            var opened = false;
            try { opened = LoadCopy(copy.Read(), copy.Extension); }
            catch (Exception e) { problem = e.Message; }
            if (!opened)
            {
                copy.Dispose();
                XtraMessageBox.Show(this, $"The copy of {copy.Title} could not be opened. It is still in {RecoveryCopy.Folder}\n\n{problem}", "Woord", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            // No current file name, so Save asks for one: the user has to compare it with the original first.
            var options = richEditControl.Options.DocumentSaveOptions;
            (options.CurrentFileName, options.DefaultFileName) = ("", copy.Title + copy.Extension);
            richEditControl.Modified = true;
            ShowTitle(copy.Title + Recovered);
            Autosave.Own(copy);
        }

        /// <summary>The title of a converted PDF is not its file name: the document has not been saved yet.</summary>
        void ShowTitle(string? unsavedTitle)
        {
            title = unsavedTitle;
            var file = Path.GetFileName(richEditControl.Options.DocumentSaveOptions.CurrentFileName);
            Text = $"{(string.IsNullOrEmpty(file) ? title ?? "New document" : file)}{(richEditControl.Modified ? "*" : "")} - Woord";
        }

        void ShowOpenDialog()
        {
            using var dialog = new XtraOpenFileDialog { Filter = OpenFilter };
            if (dialog.ShowDialog(this) == DialogResult.OK && (SheetForm.IsSheet(dialog.FileName) || ConfirmClose())) OpenFile(dialog.FileName);
        }

        async void OpenFile(string path)
        {
            if (SheetForm.IsSheet(path)) { Program.OpenWindow(path); return; } // the document here stays open
            if (busy != null) return; // one at a time
            chat?.Stop(); // it was about the document that is open now, and converting a PDF takes a while
            var before = title;
            try
            {
                if (PdfToDocumentConverter.IsPdf(path)) await OpenPdf(path);
                else
                {
                    title = null;
                    richEditControl.LoadDocument(path);
                    siStatus.Caption = "";
                }
            }
            catch (OperationCanceledException) { if (!IsDisposed) siStatus.Caption = "Cancelled"; }
            catch (Exception e)
            {
                if (IsDisposed) return;
                siStatus.Caption = "";
                ShowTitle(before);
                XtraMessageBox.Show(this, $"{Path.GetFileName(path)} could not be opened.\n\n{e.Message}", "Woord", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        async Task OpenPdf(string path)
        {
            var progress = new Progress<string>(text => { if (busy != null) siStatus.Caption = $"{Path.GetFileName(path)}: {text}"; });
            PdfConversion? result = null;
            await RunBusy(async cancellation =>
            {
                var bytes = await File.ReadAllBytesAsync(path, cancellation);
                for (string? password = null; result == null;)
                    try
                    {
                        var current = password;
                        result = await Task.Run(() => PdfToDocumentConverter.Convert(new MemoryStream(bytes), current, progress, cancellation), cancellation);
                    }
                    catch (DevExpress.Pdf.PdfIncorrectPasswordException)
                    {
                        password = AskPassword(path, retry: password != null) ?? throw new OperationCanceledException();
                    }
                cancellation.ThrowIfCancellationRequested();

                richEditControl.LoadDocument(result.Docx, DocumentFormat.OpenXml);
                // No current file name, so Save asks for one instead of writing over the PDF.
                var options = richEditControl.Options.DocumentSaveOptions;
                options.CurrentFileName = "";
                options.DefaultFileName = Path.GetFileNameWithoutExtension(path) + ".docx";
                richEditControl.Modified = true;
                ShowTitle(Path.GetFileNameWithoutExtension(path) + " (converted)"); // also the name for Export, so not that of the source
            });
            if (IsDisposed) return;
            siStatus.Caption = string.Join("  ", [
                $"Converted {result!.Pages} page{(result.Pages == 1 ? "" : "s")}{(result.RecognizedPages > 0 ? $", {result.RecognizedPages} read from scans" : "")}.",
                .. result.Notes]);
        }

        /// <summary>Runs a long action with the window locked and a Cancel button in the status bar.</summary>
        async Task RunBusy(Func<CancellationToken, Task> action)
        {
            if (busy != null) throw new OperationCanceledException(); // one at a time
            using var cancel = busy = new CancellationTokenSource();
            ribbonControl.Enabled = richEditControl.Enabled = false;
            cancelItem.Visibility = BarItemVisibility.Always;
            try { await action(cancel.Token); }
            finally
            {
                busy = null; // from here on, late progress reports are ignored
                if (!IsDisposed)
                {
                    ribbonControl.Enabled = richEditControl.Enabled = true;
                    cancelItem.Visibility = BarItemVisibility.Never;
                    richEditControl.Focus();
                }
            }
        }

        Task writing = Task.CompletedTask;

        /// <summary>Writes a file in the background. The program ends only after it, or a file could stay half written.</summary>
        Task Write(Action write, CancellationToken cancellation) => writing = Task.Run(write, cancellation);

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            try { writing.Wait(TimeSpan.FromSeconds(30)); } // it has been cancelled by now, but not every step looks at that
            catch (AggregateException) { }
        }

        void SaveSettings(Action<AppSettings> change)
        {
            try { settings = AppSettings.Update(change); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                change(settings); // in this window it counts anyway
                XtraMessageBox.Show(this, $"The settings could not be saved.\n\n{e.Message}", "Woord", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        string? AskPassword(string path, bool retry)
        {
            using var edit = new TextEdit();
            edit.Properties.UseSystemPasswordChar = true;
            var args = new XtraInputBoxArgs
            {
                Owner = this,
                Caption = Path.GetFileName(path),
                Prompt = retry ? "That password is not correct. Try again:" : "This PDF is protected. Password:",
                Editor = edit,
                DefaultResponse = ""
            };
            return XtraInputBox.Show(args) as string;
        }

        void ExportToPdf()
        {
            var name = richEditControl.Options.DocumentSaveOptions.CurrentFileName;
            using var dialog = new XtraSaveFileDialog
            {
                Filter = "PDF|*.pdf",
                DefaultExt = "pdf",
                InitialDirectory = string.IsNullOrEmpty(name) ? "" : Path.GetDirectoryName(name),
                FileName = (string.IsNullOrEmpty(name) ? title ?? "Document" : Path.GetFileNameWithoutExtension(name)) + ".pdf"
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                SafeFile.Write(dialog.FileName, richEditControl.ExportToPdf);
                siStatus.Caption = $"Saved {dialog.FileName}";
            }
            catch (Exception e)
            {
                XtraMessageBox.Show(this, $"The PDF could not be saved.\n\n{e.Message}", "Woord", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>False when the document itself is not saved: cancelled, a PDF, or it went wrong. The user knows by then.</summary>
        bool SaveOrTell(bool ask = false)
        {
            try { return Save(ask); }
            catch (Exception e)
            {
                XtraMessageBox.Show(this, $"The document could not be saved.\n\n{e.Message}", "Woord", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        /// <summary>Asks for a name when there is none yet, or when <paramref name="ask"/> says so (Save As), with the dialog of the editor.</summary>
        internal bool Save(bool ask = false)
        {
            var options = richEditControl.Options.DocumentSaveOptions;
            // A macro that calls SaveDocumentAs itself can leave a PDF as the file of the document; saving into that would never end.
            if (!ask && !string.IsNullOrEmpty(options.CurrentFileName) && options.CurrentFormat != DocumentFormat.Undefined && options.CurrentFormat != Pdf)
                return SaveTo(options.CurrentFileName, options.CurrentFormat, saveAs: false);
            using var dialog = new DocumentExportHelper(EditorLocks.ModelOf(((IRichEditControl)richEditControl).InnerControl));
            if (dialog.InvokeExportDialog(this, richEditControl.GetService<IDocumentExportManagerService>()) is not { } target) return false;
            return SaveTo(target.FileName, target.Exporter.Format, saveAs: true);
        }

        internal static readonly DocumentFormat Pdf = new DevExpress.XtraRichEdit.Export.PdfDocumentExporter().Format; // DocumentFormat.Pdf is internal

        /// <summary>
        /// What the editor does itself, except for two things. The old file stays until the new one is whole. And a PDF is a copy, as in the
        /// Excel window: the editor would go on with the PDF and call the document saved.
        /// </summary>
        internal bool SaveTo(string path, DocumentFormat format, bool saveAs)
        {
            var pdf = format == Pdf;
            Cursor.Current = Cursors.WaitCursor;
            try { SafeFile.Write(path, pdf ? richEditControl.ExportToPdf : stream => SaveDocumentToStream(((IRichEditControl)richEditControl).InnerControl, stream, new(format, path, null), saveAs)); }
            finally { Cursor.Current = Cursors.Default; }
            if (pdf)
            {
                if (richEditControl.Modified) XtraMessageBox.Show(this, $"{Path.GetFileName(path)} is a copy. The changes in the document itself have not been saved yet.", "Woord", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return !richEditControl.Modified;
            }
            var options = richEditControl.Options.DocumentSaveOptions;
            (options.CurrentFileName, options.CurrentFormat) = (path, format);
            richEditControl.Modified = false;
            return true;
        }

        // Internal to DevExpress, so check it at the next upgrade. The public ones do not know the path (the pictures of HTML need
        // it) or that it is a Save As (which starts the revision and the creation date again).
        [UnsafeAccessor(UnsafeAccessorKind.Method)]
        static extern void SaveDocumentToStream(InnerRichEditDocumentServer server, Stream stream, ExportParameters<DocumentFormat, bool> parameters, bool isSaveAs);

        // The same without the revision number and the date.
        [UnsafeAccessor(UnsafeAccessorKind.StaticMethod)]
        static extern void SaveDocumentCore(InnerRichEditDocumentServer? type, DocumentModel model, Stream stream, DocumentFormat format, string targetUri);

        /// <summary>Offers to save unsaved work. False means: keep the document open.</summary>
        bool ConfirmClose()
        {
            chat?.Stop(); // or it could go on changing the document behind the question
            if (!richEditControl.Modified) return true;
            var answer = XtraMessageBox.Show(this, "Do you want to save your changes?", "Woord", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
            return answer == DialogResult.No || answer == DialogResult.Yes && SaveOrTell();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (macroRunning) e.Cancel = true; // it would go on with a window that is gone
            base.OnFormClosing(e);
            if (!e.Cancel) e.Cancel = !ConfirmClose();
            Autosave.MayGo(!e.Cancel);
            if (!e.Cancel) busy?.Cancel();
        }

        sealed class CommandFactory(Form1 form, IRichEditCommandFactoryService inner) : IRichEditCommandFactoryService
        {
            public RichEditCommand CreateCommand(RichEditCommandId id) =>
                id == RichEditCommandId.FileOpen ? new OpenCommand(form)
                : id == RichEditCommandId.FileSave ? new SaveCommand(form)
                : id == RichEditCommandId.FileSaveAs ? new SaveAsCommand(form)
                : inner.CreateCommand(id);
        }

        sealed class OpenCommand(Form1 form) : LoadDocumentCommand(form.richEditControl)
        {
            protected override void ExecuteCore() => form.ShowOpenDialog();
        }

        sealed class SaveCommand(Form1 form) : SaveDocumentCommand(form.richEditControl)
        {
            protected override void ExecuteCore() => form.SaveOrTell();
        }

        sealed class SaveAsCommand(Form1 form) : SaveDocumentAsCommand(form.richEditControl)
        {
            protected override void ExecuteCore() => form.SaveOrTell(ask: true);
        }
    }
}
