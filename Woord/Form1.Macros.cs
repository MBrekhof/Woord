using DevExpress.XtraBars;
using DevExpress.XtraBars.Ribbon;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Repository;
using DevExpress.XtraRichEdit;
using Woord.Macros;

namespace Woord
{
    /// <summary>The Macros page of the ribbon, running a macro on the document, and the copy that is left when a macro never ended.</summary>
    public partial class Form1
    {
        readonly RepositoryItemComboBox macroNames = new() { TextEditStyle = DevExpress.XtraEditors.Controls.TextEditStyles.DisableTextEditor, NullText = "Choose a macro" };
        BarEditItem macroChoice = null!;
        MacroForm? macroWindow;
        bool macroRunning;
        RecoveryCopy? recovered; // what is open in this window, until it closes

        void InitializeMacros()
        {
            macroChoice = new BarEditItem(ribbonControl.Manager, macroNames) { Caption = "Macro", EditWidth = 200, Hint = "The macros are files in " + MacroFiles.Folder };
            macroChoice.ShowingEditor += (_, _) => ShowMacros(); // another window, or another editor, may have added one
            var run = Button("Run", "xaf/action_debug_start;Svg", "Run the chosen macro on this document", RunChosenMacro);
            var edit = Button("Edit", "edit/edit;Svg", "Open the chosen macro in the macro window", () => { if (ChosenMacro() is { } name) OpenMacroWindow().Open(name); });
            var create = Button("New", "actions/new;Svg", "Write a new macro in C#", () => OpenMacroWindow().New());

            var page = new RibbonPage("Macros");
            foreach (var (text, items) in new (string, BarItem[])[] { ("Run", [macroChoice, run]), ("Write", [edit, create]) })
            {
                var group = new RibbonPageGroup(text) { CaptionButtonVisible = DevExpress.Utils.DefaultBoolean.False };
                group.ItemLinks.AddRange(items);
                page.Groups.Add(group);
            }
            ribbonControl.Pages.Insert(ribbonControl.Pages.IndexOf(mailingsRibbonPage1) + 2, page); // after AI
            ShowMacros();
            FormClosed += (_, _) => recovered?.Delete(); // the user has answered the question about saving it
        }

        void ShowMacros(string? select = null)
        {
            string[] names;
            try { names = MacroFiles.Names(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { siStatus.Caption = $"The macros could not be read. {e.Message}"; return; }
            macroNames.Items.Clear();
            macroNames.Items.AddRange(names);
            if (select != null) macroChoice.EditValue = select;
            else if (macroChoice.EditValue is not string now || !names.Contains(now, StringComparer.OrdinalIgnoreCase)) macroChoice.EditValue = names.FirstOrDefault();
        }

        string? ChosenMacro()
        {
            ShowMacros();
            if (macroChoice.EditValue is string name) return name;
            siStatus.Caption = "There are no macros yet. Write one with New, or ask the chat for one.";
            return null;
        }

        MacroForm OpenMacroWindow(Action<MacroForm>? before = null)
        {
            if (macroWindow is not { IsDisposed: false })
            {
                macroWindow = new MacroForm(RunMacro);
                macroWindow.Saved += name => ShowMacros(name);
            }
            before?.Invoke(macroWindow);
            if (macroWindow.Visible) macroWindow.Activate(); else macroWindow.Show(this);
            return macroWindow;
        }

        async void RunChosenMacro()
        {
            if (ChosenMacro() is not { } name) return;
            string? code;
            try { code = MacroFiles.Read(name); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { TellAboutMacro($"{name} could not be read.\n\n{e.Message}"); return; }
            if (code != null) await RunMacro(name, code);
        }

        /// <summary>Only ever called because the user pressed Run.</summary>
        async Task RunMacro(string name, string code)
        {
            if (macroRunning) return;
            if (richEditControl.IsDisposed) { TellAboutMacro("An earlier macro closed the document. Close this window and start Woord again."); return; }
            if (busy != null) { TellAboutMacro($"{name} cannot run now: Woord is still busy with this document."); return; }
            using var running = busy = new CancellationTokenSource(); // before the first await, so that a second Run stops above
            macroRunning = true;
            if (macroWindow != null) macroWindow.Running = true;
            chat?.Stop();
            // Not Enabled = false, as RunBusy does: the commands of a disabled editor do nothing, and a macro may use them.
            var block = new InputBlock(this, macroWindow);
            Application.AddMessageFilter(block);
            var behavior = richEditControl.Options.Behavior;
            var drop = behavior.Drop;
            behavior.Drop = DocumentCapability.Disabled; // that comes past the filter

            var options = richEditControl.Options.DocumentSaveOptions;
            var (file, format, newName, modified, unsavedTitle) = (options.CurrentFileName, options.CurrentFormat, options.DefaultFileName, richEditControl.Modified, title);
            var path = MacroFiles.PathOf(name);
            RecoveryCopy? copy = null;
            byte[] before = [];
            MacroResult? result = null;
            IReadOnlyList<MacroProblem> problems = [];
            string? failure = null;
            try
            {
                siStatus.Caption = $"Preparing {name}...";
                (var run, problems) = await Macro.Compile(code, path);
                if (run != null)
                {
                    before = richEditControl.SaveDocument(DocumentFormat.OpenXml);
                    copy = RecoveryCopy.Create(before, string.IsNullOrEmpty(file) ? title ?? "New document" : Path.GetFileNameWithoutExtension(file));
                    siStatus.Caption = $"Running {name}...";
                    ribbonStatusBar.Refresh(); // a macro that does not await leaves no time to paint
                    result = await Macro.Run(run, path, richEditControl, records);
                }
            }
            catch (Exception e) { failure = e.Message; }
            finally
            {
                // What the user typed and clicked while the window was frozen is still waiting: let the filter have it, not the
                // document, and let a second F5 find that the macro is still running.
                try { if (!IsDisposed && result?.Broken != true) Application.DoEvents(); }
                finally
                {
                    Application.RemoveMessageFilter(block);
                    if (!richEditControl.IsDisposed) behavior.Drop = drop;
                    macroRunning = false;
                    if (macroWindow != null) macroWindow.Running = false;
                    busy = null;
                }
            }
            if (IsDisposed) { copy?.Dispose(); return; }
            siStatus.Caption = "";

            if (failure != null) TellAboutMacro($"{name} was not run.\n\n{failure}");
            else if (result?.Problem is { } problem) problems = [problem];
            if (result?.Broken == true)
            {
                copy!.Dispose(); // and stays: it is offered at the next start
                TellAboutMacro($"{name} left the editor in a state that Woord could not repair. Close this window without saving and start Woord again. It offers the document as it was before the macro.");
                return;
            }
            if (result?.Replaced == true)
            {
                // The document counts as new now, but the user has not saved this text anywhere.
                richEditControl.Modified = true;
                RefreshRecord(); // the event of a loaded document does not come during a macro
                ShowTitle(title);
                if (XtraMessageBox.Show(this, $"{name} replaced the whole document, so Undo cannot bring the old one back.\n\nKeep the new document?\nNo goes back to the document as it was before the macro.",
                    "Woord", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.No)
                {
                    richEditControl.LoadDocument(before, DocumentFormat.OpenXml);
                    (options.CurrentFileName, options.CurrentFormat, options.DefaultFileName) = (file, format, newName);
                    richEditControl.Modified = modified;
                    ShowTitle(unsavedTitle);
                }
            }
            copy?.Delete();
            if (failure != null) return;
            if (problems.Count == 0 && string.IsNullOrWhiteSpace(result?.Output) && macroWindow is not { IsDisposed: false, Visible: true })
            {
                siStatus.Caption = $"{name} is done.{(result?.Replaced == true ? "" : " Undo takes it back.")}";
                return;
            }
            OpenMacroWindow(window => { if (!window.Visible) window.Open(name); }).Report(name, code, result?.Output ?? "", problems);
        }

        Task ProposeMacro(string name, string code, CancellationToken cancellation) => InvokeAsync(() =>
        {
            cancellation.ThrowIfCancellationRequested(); // Stop may have come while this was waiting its turn
            OpenMacroWindow(window => window.Propose(name, code));
        }, cancellation);

        void TellAboutMacro(string text) => XtraMessageBox.Show(this, text, "Woord", MessageBoxButtons.OK, MessageBoxIcon.Warning);

        /// <summary>A window that was killed during a macro left a copy of its document.</summary>
        void OfferRecovery(bool here)
        {
            string[] left;
            try { left = RecoveryCopy.Abandoned(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
            // Held during the question, so that another window that starts now does not ask the same.
            if (left.Select(RecoveryCopy.Claim).FirstOrDefault(c => c != null) is not { } copy) return;
            switch (XtraMessageBox.Show(this, $"Woord was stopped while a macro was running. There is a copy of the document from just before it:\n\n{copy.Title}, {copy.Time:g}\n\nOpen it? No throws the copy away.",
                "Woord", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question))
            {
                case DialogResult.Yes when here: OpenRecovered(copy); break;
                case DialogResult.Yes:
                    copy.Dispose();
                    Program.OpenWindow(Program.Recover, copy.FileName);
                    break;
                case DialogResult.No: copy.Delete(); break;
                default: copy.Dispose(); break; // asked again at the next start
            }
        }

        void OpenRecovered(RecoveryCopy? copy)
        {
            if (copy == null)
            {
                TellAboutMacro("That copy is already open in another window, or it is gone.");
                return;
            }
            try
            {
                richEditControl.LoadDocument(copy.Read(), DocumentFormat.OpenXml);
                // No current file name, so Save asks for one: the user has to compare it with the original first.
                var options = richEditControl.Options.DocumentSaveOptions;
                (options.CurrentFileName, options.DefaultFileName) = ("", copy.Title + ".docx");
                richEditControl.Modified = true;
                ShowTitle(copy.Title + " (recovered)");
                recovered = copy;
            }
            catch (Exception e)
            {
                copy.Dispose();
                TellAboutMacro($"The copy could not be opened. It is still in {RecoveryCopy.Folder}\n\n{e.Message}");
            }
        }

        /// <summary>Swallows keys and the mouse while a macro runs. A dialog of the macro itself is another window, and gets them.</summary>
        sealed class InputBlock(params Form?[] windows) : IMessageFilter
        {
            public bool PreFilterMessage(ref Message m) =>
                m.Msg is >= 0x0100 and <= 0x0109 or >= 0x0200 and <= 0x020E or >= 0x00A0 and <= 0x00AD or >= 0x0240 and <= 0x024F // keys, mouse, mouse on the frame, touch
                && FromChildHandle(m.HWnd)?.FindForm() is { } form && windows.Contains(form);
        }
    }
}
