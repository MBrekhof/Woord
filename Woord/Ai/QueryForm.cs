using System.Data;
using DevExpress.LookAndFeel;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using Woord.MailMerge;

namespace Woord.Ai;

/// <summary>Shows the query that the chat wrote. Nothing runs before the user presses Run, and then exactly what is in the box.</summary>
public sealed class QueryForm : XtraForm
{
    internal readonly MemoEdit query = new() { Dock = DockStyle.Fill };
    internal readonly ComboBoxEdit show = new() { Width = 140 };
    internal readonly SimpleButton run = new() { Text = "Run" }, insert = new() { Text = "Insert", Enabled = false }, correct = new() { Text = "Let the chat correct it", Visible = false },
        cancel = new() { Text = "Cancel", DialogResult = DialogResult.Cancel };
    internal readonly LabelControl status = Line();
    internal readonly GridControl grid = new() { Dock = DockStyle.Fill, TabStop = false };
    readonly GridView view;
    readonly Func<string, CancellationToken, Task<DataTable>> runner;
    CancellationTokenSource? running;
    DataTable? records;
    ChartNumbers? numbers;

    public Answer? Result { get; private set; }

    ChartKind? Kind => show.SelectedIndex <= 0 ? null : (ChartKind)(show.SelectedIndex - 1);

    /// <param name="runner">Runs the query, and gives one record more than fits in a table when there are more.</param>
    public QueryForm(string source, string text, ChartKind? kind, Func<string, CancellationToken, Task<DataTable>> runner)
    {
        this.runner = runner;
        Text = "Ask your data";
        ClientSize = new Size(760, 620);
        MinimumSize = new Size(560, 480);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = MinimizeBox = false;

        // Written by the model after reading text of others, so what cannot be seen has to show.
        query.Text = ApprovalForm.Unmasked(text).ReplaceLineEndings();
        query.Properties.Appearance.Font = new Font("Consolas", 10);
        query.Properties.Appearance.Options.UseFont = true;
        query.EditValueChanged += (_, _) => Forget();
        view = new GridView(grid) { OptionsBehavior = { Editable = false }, OptionsView = { ShowGroupPanel = false, ColumnAutoWidth = false } };
        grid.MainView = view;
        show.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        show.Properties.Items.AddRange(["Table", .. Enum.GetNames<ChartKind>().Select(k => $"{k} chart")]);
        show.SelectedIndex = kind == null ? 0 : (int)kind + 1;
        show.SelectedIndexChanged += (_, _) => Check();
        Tell("The chat wrote this query. Read it before you run it.");

        run.Click += async (_, _) => { if (running == null) await Run(); else Stop(); };
        insert.Click += (_, _) => { Result = new(records!, Kind, numbers); DialogResult = DialogResult.OK; };
        correct.Click += (_, _) => { Result = new(new DataTable(), null, null, problem); DialogResult = DialogResult.OK; };
        // No default button: this window can appear while the user is typing.
        CancelButton = cancel;

        var name = Line();
        name.Text = $"Query for {source}";
        // About functions, which no check can look into.
        var notice = Line();
        notice.Text = "The query can only read, unless it uses a function of the database that does more. What you insert becomes part of the document, and the chat can read the document.";
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Margin = new Padding(0, 8, 0, 0) };
        foreach (var button in new[] { cancel, insert, run, correct })
        {
            button.AutoSize = true;
            button.MinimumSize = new Size(90, 26);
            buttons.Controls.Add(button);
        }
        var choice = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 0) };
        choice.Controls.AddRange([new LabelControl { Text = "Insert as", Margin = new Padding(0, 6, 8, 0) }, show]);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(12) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var (control, style) in new (Control, RowStyle)[]
        {
            (name, new(SizeType.Absolute, 24)), (query, new(SizeType.Percent, 45)), (status, new(SizeType.Absolute, 44)), (grid, new(SizeType.Percent, 55)),
            (choice, new(SizeType.Absolute, 42)), (notice, new(SizeType.Absolute, 36)), (buttons, new())
        })
        {
            layout.RowStyles.Add(style);
            layout.Controls.Add(control);
        }
        Controls.Add(layout);
        // Only now: this scales what is on the form at this moment.
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        ActiveControl = query;
        // Or the first key that the user types would replace all of it.
        void Start()
        {
            query.Select(0, 0);
            query.ScrollToCaret();
        }
        query.Enter += (_, _) => Start();
        Shown += (_, _) => Start();
    }

    static LabelControl Line()
    {
        var label = new LabelControl { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, AutoEllipsis = true, AllowHtmlString = false, UseMnemonic = false };
        label.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        label.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Top;
        label.Appearance.Options.UseTextOptions = true;
        return label;
    }

    string? problem; // of the query itself, that the chat may know

    void Tell(string text, bool error = false)
    {
        status.Text = status.ToolTip = text;
        status.Appearance.ForeColor = error ? DXSkinColors.ForeColors.Critical : Color.Empty;
    }

    /// <summary>The records on show always belong to the query on show.</summary>
    void Forget()
    {
        (records, numbers, problem) = (null, null, null);
        grid.DataSource = null;
        insert.Enabled = correct.Visible = false;
        if (running == null) Tell("");
    }

    async Task Run()
    {
        var text = query.Text;
        if (string.IsNullOrWhiteSpace(text)) return;
        using var cancellation = running = new CancellationTokenSource();
        Forget();
        query.Properties.ReadOnly = true;
        run.Text = "Stop";
        Tell("Running...");
        try
        {
            var table = await runner(text, cancellation.Token);
            if (IsDisposed || running != cancellation) return;
            records = table;
            view.Columns.Clear();
            grid.DataSource = table;
            view.BestFitColumns();
        }
        catch (Exception e)
        {
            if (IsDisposed || running != cancellation) return;
            problem = e is QueryException ? e.Message : null;
            correct.Visible = problem != null;
            Tell(e.Message, error: true);
        }
        Ready();
        Check();
    }

    void Stop()
    {
        var cancellation = running;
        Ready();
        Tell("Stopped.");
        cancellation?.Cancel();
    }

    void Ready()
    {
        running = null;
        query.Properties.ReadOnly = false;
        run.Text = "Run";
    }

    /// <summary>Whether the records can become what is chosen. Here, because the reason can say something about the records, and that stays in this window.</summary>
    void Check()
    {
        if (records == null) return;
        numbers = null;
        insert.Enabled = false;
        var (rows, columns) = (records.Rows.Count, records.Columns.Count);
        var more = rows > DocumentTools.MaxTableRows;
        try
        {
            if (rows == 0) throw new ChartException("There are no records in the answer.");
            var note = more ? $"More than {DocumentTools.MaxTableRows:n0} records. A table gets the first {DocumentTools.MaxTableRows:n0}." : $"{rows:n0} records, {columns} columns.";
            if (Kind is not { } kind)
            {
                if (columns > DocumentTools.MaxTableColumns) throw new ChartException($"The answer has {columns} columns, and a table in Word has at most {DocumentTools.MaxTableColumns}.");
            }
            else
            {
                if (more) throw new ChartException("There are too many records for a chart. Let the query group them.");
                if (columns < 2) throw new ChartException("A chart needs two columns or more: first the names of the groups, then the numbers.");
                var names = records.Columns.Cast<DataColumn>().Select(c => c.ColumnName).ToArray();
                var made = ChartNumbers.FromRecords(records, names[0], "none", names[1..], 0, kind == ChartKind.Scatter, out note);
                if (kind != ChartKind.Scatter && made.Labels.Distinct().Count() < made.Labels.Length)
                    throw new ChartException($"Some names in {names[0]} occur more than once, so the chart would show them more than once. Let the query group by it.");
                made.Check(kind);
                numbers = made;
            }
            insert.Enabled = true;
            Tell(note);
        }
        catch (ChartException e) { Tell(e.Message, error: true); }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        var cancellation = running;
        running = null;
        cancellation?.Cancel();
        base.OnFormClosed(e);
    }

    public static Answer? Ask(IWin32Window owner, MergeSource source, string text, ChartKind? kind, CancellationToken cancellation)
    {
        using var form = new QueryForm($"{source.Name} ({source.KindName})", text, kind, (q, c) => source.AskAsync(q, DocumentTools.MaxTableRows + 1, c));
        form.CloseWhen(cancellation);
        return form.ShowDialog(owner) == DialogResult.OK ? form.Result : null;
    }

    /// <summary>Closes by itself when the chat is stopped from outside, such as when Windows shuts down.</summary>
    internal void CloseWhen(CancellationToken cancellation) =>
        Shown += (_, _) =>
        {
            var registration = cancellation.Register(() => { if (IsHandleCreated) BeginInvoke(Close); });
            FormClosed += (_, _) => registration.Dispose();
        };
}
