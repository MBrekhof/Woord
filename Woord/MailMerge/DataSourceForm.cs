using System.Data;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;

namespace Woord.MailMerge;

/// <summary>Chooses the records for a mail merge: a text file or a database query, with a preview.</summary>
public sealed class DataSourceForm : XtraForm
{
    const int PreviewRows = 100;

    readonly ComboBoxEdit kind = new(), delimiter = new(), tables = new();
    readonly ButtonEdit file = new();
    readonly CheckEdit header = new() { Text = "The first line has the column names" };
    readonly MemoEdit connection = new(), query = new();
    readonly SimpleButton connect = new() { Text = "Connect" }, preview = new() { Text = "Preview" };
    readonly SimpleButton ok = new() { Text = "Use this data" }, cancel = new() { Text = "Cancel", DialogResult = DialogResult.Cancel };
    readonly GridControl grid = new();
    readonly LabelControl status = new() { AutoSizeMode = LabelAutoSizeMode.None, AutoEllipsis = true };
    readonly TableLayoutPanel csvPanel = Rows(), databasePanel = Rows();
    readonly CancellationTokenSource closing = new();
    bool busy;

    static readonly (string Name, SourceKind Kind)[] Kinds =
        [("Text file (CSV)", SourceKind.Csv), ("SQL Server", SourceKind.SqlServer), ("PostgreSQL", SourceKind.PostgreSql), ("SQLite", SourceKind.Sqlite)];
    static readonly (string Name, char? Value)[] Delimiters =
        [("Find out", null), ("Semicolon  ;", ';'), ("Comma  ,", ','), ("Tab", '\t'), ("Vertical bar  |", '|')];

    /// <summary>The choice and its records, after OK.</summary>
    public MergeSource Source { get; private set; }
    public DataTable Records { get; private set; } = new();

    public DataSourceForm(MergeSource source)
    {
        Source = source;
        Text = "Mail merge data";
        ClientSize = new Size(760, 620);
        MinimumSize = new Size(560, 480);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = MinimizeBox = MaximizeBox = false;

        foreach (var box in new[] { kind, delimiter, tables }) box.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        kind.Properties.Items.AddRange(Kinds.Select(k => k.Name).ToArray());
        delimiter.Properties.Items.AddRange(Delimiters.Select(d => d.Name).ToArray());
        file.Properties.NullValuePrompt = "Choose a .csv or .txt file";
        connection.Height = 52;
        query.Height = 90;

        Add(csvPanel, "File", file);
        Add(csvPanel, "Separator", delimiter);
        Add(csvPanel, "", header);
        Add(databasePanel, "Connection", connection);
        Add(databasePanel, "", connect);
        Add(databasePanel, "Table", tables);
        Add(databasePanel, "Query", query);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 6 };
        foreach (var style in new[] { SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent, SizeType.AutoSize })
            layout.RowStyles.Add(new RowStyle(style, 100));
        var top = Rows();
        Add(top, "Data from", kind);
        var view = new GridView(grid) { OptionsBehavior = { Editable = false }, OptionsView = { ShowGroupPanel = false, ColumnAutoWidth = false } };
        grid.MainView = view;
        grid.Dock = DockStyle.Fill;
        var previewRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0, 6, 0, 0) };
        previewRow.ColumnStyles.Add(new ColumnStyle());
        previewRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        status.Dock = DockStyle.Fill;
        previewRow.Controls.Add(preview, 0, 0);
        previewRow.Controls.Add(status, 1, 0);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Margin = new Padding(0, 6, 0, 0) };
        foreach (var b in new[] { ok, cancel, preview, connect }) b.MinimumSize = new Size(100, 26);
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        // A row of its own for each: a hidden panel would otherwise let the next ones move up.
        foreach (var (row, control) in new Control[] { top, csvPanel, databasePanel, previewRow, grid, buttons }.Index()) layout.Controls.Add(control, 0, row);
        Controls.Add(layout);
        // Only now: this scales what is on the form at this moment.
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        AcceptButton = ok;
        CancelButton = cancel;

        kind.SelectedIndex = Array.FindIndex(Kinds, k => k.Kind == source.Kind);
        file.Text = source.FilePath;
        delimiter.SelectedIndex = Math.Max(0, Array.FindIndex(Delimiters, d => d.Value == source.Delimiter));
        header.Checked = source.HasHeader;
        connection.Text = source.ConnectionString;
        query.Text = source.Query;
        ShowKind();

        kind.SelectedIndexChanged += (_, _) => { tables.Properties.Items.Clear(); tables.Text = ""; ShowKind(); };
        file.ButtonClick += (_, _) => Browse();
        connect.Click += async (_, _) => await Run("Connecting...", async cancellation =>
        {
            var names = await Choice().TablesAsync(cancellation);
            tables.Properties.Items.Clear();
            tables.Properties.Items.AddRange(names);
            return $"Connected, {names.Count} tables and views.";
        });
        tables.SelectedIndexChanged += async (_, _) =>
        {
            if (tables.SelectedIndex < 0) return;
            query.Text = $"SELECT * FROM {tables.Text}";
            await Preview();
        };
        preview.Click += async (_, _) => await Preview();
        delimiter.SelectedIndexChanged += async (_, _) => { if (file.Text.Length > 0) await Preview(); };
        header.CheckedChanged += async (_, _) => { if (file.Text.Length > 0) await Preview(); };
        ok.Click += async (_, _) => await Run("Reading all records...", async cancellation =>
        {
            var choice = Choice();
            var records = await choice.LoadAsync(cancellation: cancellation);
            if (records.Rows.Count == 0) return "There are no records in this data.";
            (Source, Records) = (choice, records);
            DialogResult = DialogResult.OK;
            return "";
        });
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!e.Cancel) closing.Cancel();
    }

    MergeSource Choice() => new()
    {
        Kind = Kinds[kind.SelectedIndex].Kind,
        FilePath = file.Text.Trim().Trim('"'),
        Delimiter = Delimiters[delimiter.SelectedIndex].Value,
        HasHeader = header.Checked,
        ConnectionString = connection.Text.Trim(),
        Query = query.Text.Trim()
    };

    void ShowKind()
    {
        var choice = Kinds[kind.SelectedIndex].Kind;
        csvPanel.Visible = choice == SourceKind.Csv;
        databasePanel.Visible = choice != SourceKind.Csv;
        connection.Properties.NullValuePrompt = choice switch
        {
            SourceKind.SqlServer => "Server=myserver;Database=mydb;Integrated Security=true;TrustServerCertificate=true",
            SourceKind.PostgreSql => "Host=myserver;Database=mydb;Username=me;Password=...",
            _ => @"C:\path\to\file.db"
        };
        status.Text = "";
        grid.DataSource = null;
    }

    async void Browse()
    {
        using var dialog = new XtraOpenFileDialog { Filter = "Text files|*.csv;*.txt;*.tsv|All files|*.*" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        file.Text = dialog.FileName;
        await Preview();
    }

    Task Preview() => Run("Reading...", async cancellation =>
    {
        grid.DataSource = null; // not the old records next to a new error
        var records = await Choice().LoadAsync(PreviewRows, cancellation);
        ((GridView)grid.MainView).Columns.Clear();
        grid.DataSource = records;
        ((GridView)grid.MainView).BestFitColumns();
        return records.Rows.Count < PreviewRows ? $"{records.Rows.Count} records" : $"The first {PreviewRows} records";
    });

    /// <summary>Runs one action at a time and shows its result, or what went wrong, below the choices.</summary>
    async Task Run(string doing, Func<CancellationToken, Task<string>> action)
    {
        if (busy) return;
        busy = true;
        status.Text = doing;
        status.Appearance.ForeColor = Color.Empty;
        var focused = ActiveControl;
        SetEnabled(false); // the choices too: a change while reading would not be in the preview
        try { status.Text = await action(closing.Token); }
        catch (Exception e)
        {
            if (IsDisposed || closing.IsCancellationRequested) return;
            status.Text = status.ToolTip = e.Message.ReplaceLineEndings(" ");
            status.Appearance.ForeColor = DevExpress.LookAndFeel.DXSkinColors.ForeColors.Critical;
        }
        finally
        {
            busy = false;
            if (!IsDisposed)
            {
                SetEnabled(true);
                focused?.Focus();
            }
        }
    }

    void SetEnabled(bool enabled)
    {
        foreach (var control in new Control[] { ok, preview, kind, csvPanel, databasePanel }) control.Enabled = enabled;
    }

    static TableLayoutPanel Rows()
    {
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return panel;
    }

    static void Add(TableLayoutPanel panel, string caption, Control control)
    {
        panel.Controls.Add(new LabelControl { Text = caption, Margin = new Padding(3, 7, 3, 3) }, 0, panel.RowCount);
        if (control is not SimpleButton) control.Dock = DockStyle.Fill;
        panel.Controls.Add(control, 1, panel.RowCount++);
    }
}
