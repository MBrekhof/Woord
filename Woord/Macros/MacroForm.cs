using System.ComponentModel;
using DevExpress.XtraEditors;

namespace Woord.Macros;

/// <summary>The window to write a macro in. There is one for each document window, and the document stays usable beside it.</summary>
public sealed class MacroForm : XtraForm
{
    const string ReadFirst = "The chat wrote this macro. Read it before you run it: a macro can do everything that you can do on this computer.";

    readonly TextEdit name = new() { Dock = DockStyle.Fill };
    readonly SimpleButton run = new() { Text = "Run (F5)" }, save = new() { Text = "Save" }, show = new() { Text = "Show", Dock = DockStyle.Right };
    readonly CodeEditor editor = new() { Dock = DockStyle.Fill };
    readonly MemoEdit output = new() { Dock = DockStyle.Fill };
    readonly LabelControl notice = new() { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, AutoEllipsis = true };
    readonly PanelControl bar = new() { Dock = DockStyle.Top, Visible = false, Padding = new Padding(8, 4, 4, 4) };
    readonly Func<string, string, Task> runMacro;

    string saved = ""; // the code as it was opened or saved
    (string Name, string Code)? onDisk; // what this window knows to be in the file
    (string Name, string Code)? proposal; // of the chat, not shown yet
    bool running;

    /// <summary>With the name of the macro.</summary>
    public event Action<string>? Saved;

    public MacroForm(Func<string, string, Task> runMacro)
    {
        this.runMacro = runMacro;
        Text = "Macro";
        ClientSize = new Size(820, 560);
        MinimumSize = new Size(480, 320);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = MinimizeBox = false;

        name.Properties.NullValuePrompt = "Name of the macro";
        name.AccessibleName = "Name";
        output.Properties.ReadOnly = true;
        output.Properties.NullValuePrompt = "What the macro prints, and errors";
        output.AccessibleName = "Output";
        output.Font = new Font("Consolas", 9.5f);

        var top = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, Padding = new Padding(6) };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var button in new[] { run, save, show }) button.MinimumSize = new Size(90, 26);
        top.Controls.Add(name, 0, 0);
        top.Controls.Add(run, 1, 0);
        top.Controls.Add(save, 2, 0);
        bar.Height = 36;
        bar.Controls.Add(notice);
        bar.Controls.Add(show);
        var parts = new SplitContainerControl { Dock = DockStyle.Fill, Horizontal = false, FixedPanel = SplitFixedPanel.Panel2, SplitterPosition = 130 };
        parts.Panel1.Controls.Add(editor);
        parts.Panel2.Controls.Add(output);
        Controls.Add(parts);
        Controls.Add(bar);
        Controls.Add(top);
        // Only now: this scales what is on the form at this moment.
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);

        run.Click += (_, _) => editor.PressRun();
        save.Click += (_, _) => editor.PressSave();
        run.Enabled = save.Enabled = false;
        editor.ReadyChanged += () => run.Enabled = save.Enabled = editor.Ready; // nobody runs what is not on the screen
        show.Click += (_, _) => { if (proposal is { } wanted && LeaveCode()) ShowProposal(wanted.Name, wanted.Code); };
        editor.RunPressed += () => { if (Listening) Run(); };
        editor.SavePressed += () => { if (Listening) Save(); };
        editor.CodeChanged += ShowTitle;
        name.EditValueChanged += (_, _) => ShowTitle();
    }

    /// <summary>Set while any macro of the document window runs. Then this one does nothing and stays open.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Running
    {
        get => running;
        set
        {
            running = value;
            if (!value) editor.IgnoreEarlierKeys();
        }
    }

    /// <summary>
    /// Run and Save come by way of the browser, so they can arrive when a macro runs or a question is open, here or in the
    /// document window. A question disables this window, which Enabled does not show but CanFocus does.
    /// </summary>
    bool Listening => !running && CanFocus;

    string MacroName => name.Text.Trim();
    bool Changed => !Same(editor.Code, saved);

    /// <summary>Monaco makes all line ends the same, and that is not a change of the user.</summary>
    static bool Same(string one, string other) => one.ReplaceLineEndings("\n") == other.ReplaceLineEndings("\n");

    void ShowTitle() => Text = $"{(MacroName == "" ? "New macro" : MacroName)}{(Changed ? "*" : "")} - Macro";

    public void New()
    {
        if (LeaveCode()) Set("", "", null);
        name.Focus();
    }

    /// <summary>False when the user stays with the code that is open now, or when there is no such macro.</summary>
    public bool Open(string macro)
    {
        if (onDisk?.Name.Equals(macro, StringComparison.OrdinalIgnoreCase) == true && Changed) return true; // the user is working on it
        if (!LeaveCode()) return false;
        try
        {
            if (MacroFiles.Read(macro) is not { } code) return false;
            Set(macro, code, (macro, code));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Tell($"{macro} could not be opened.\n\n{e.Message}");
            return false;
        }
    }

    void Set(string macro, string code, (string, string)? file)
    {
        (saved, onDisk) = (file == null ? "" : code, file);
        name.Text = macro;
        editor.Code = code;
        output.Text = "";
        if (proposal == null) bar.Visible = false;
        ShowTitle();
    }

    /// <summary>
    /// What the chat wrote. A window that was already open does not change by itself: the user could be about to press Run
    /// on what was there a moment ago.
    /// </summary>
    public void Propose(string macro, string code)
    {
        if (!Visible)
        {
            ShowProposal(macro, code);
            return;
        }
        proposal = (macro, code);
        (notice.Text, show.Visible, bar.Visible) = ($"The chat has written the macro {macro}.", true, true);
    }

    void ShowProposal(string macro, string code)
    {
        proposal = null;
        Set(macro, code, null); // not known to be on disk, so saving asks before it overwrites a macro of this name
        (notice.Text, show.Visible, bar.Visible) = (ReadFirst, false, true);
    }

    /// <summary>The outcome of a run, also of a macro that is not the one in this window.</summary>
    public void Report(string macro, string code, string printed, IReadOnlyList<MacroProblem> problems)
    {
        var lines = problems.Select(p => p.ToString()).Append(printed.TrimEnd());
        output.Text = $"{macro}: {(problems.Count == 0 ? "done" : "stopped")}\r\n{string.Join("\r\n", lines.Where(l => l != ""))}";
        if (MacroName.Equals(macro, StringComparison.OrdinalIgnoreCase) && Same(editor.Code, code)) editor.ShowProblems(problems);
    }

    async void Run()
    {
        if (!Save()) return; // a macro that never ends takes the window with it, but not the code
        if (proposal == null) bar.Visible = false;
        output.Text = "";
        await runMacro(MacroName, editor.Code);
    }

    bool Save()
    {
        var (macro, code) = (MacroName, editor.Code);
        if (MacroFiles.Problem(macro) is { } problem)
        {
            Tell(problem);
            name.Focus();
            return false;
        }
        try
        {
            if (MacroFiles.Read(macro) is { } there && !Same(there, code))
            {
                var known = onDisk is { } file && file.Name.Equals(macro, StringComparison.OrdinalIgnoreCase) && file.Code == there;
                if (!known && XtraMessageBox.Show(this, $"There is already another macro {macro}, or it was changed outside this window.\n\nReplace it?",
                    "Woord", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return false;
            }
            MacroFiles.Save(macro, code);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Tell($"{macro} could not be saved.\n\n{e.Message}");
            return false;
        }
        (saved, onDisk) = (code, (macro, code));
        ShowTitle();
        Saved?.Invoke(macro);
        return true;
    }

    /// <summary>Offers to save the code. False means: stay with it.</summary>
    bool LeaveCode()
    {
        if (!Changed) return true;
        var answer = XtraMessageBox.Show(this, $"Do you want to save the macro {MacroName}?", "Woord", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
        return answer == DialogResult.No || answer == DialogResult.Yes && Save();
    }

    /// <summary>Also asked when the document window closes, before the question about the document. Cancel stops both.</summary>
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!e.Cancel) e.Cancel = running || !LeaveCode();
    }

    protected override bool ProcessCmdKey(ref Message m, Keys keys)
    {
        if (keys == Keys.F5) editor.PressRun();
        else if (keys == (Keys.Control | Keys.S)) editor.PressSave();
        else return base.ProcessCmdKey(ref m, keys);
        return true;
    }

    void Tell(string text) => XtraMessageBox.Show(this, text, "Woord", MessageBoxButtons.OK, MessageBoxIcon.Warning);
}
