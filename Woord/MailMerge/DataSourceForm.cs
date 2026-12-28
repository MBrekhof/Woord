using System.Data;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;

namespace Woord.MailMerge;

/// <summary>The sources Woord can read records from, each a text file, an Excel file, a database query or an entity of an XAF application, with a preview.</summary>
public sealed class DataSourceForm : XtraForm
{
    const int PreviewRows = 100;

    readonly ListBoxControl list = new() { Dock = DockStyle.Fill };
    readonly SimpleButton add = new() { Text = "Add" }, remove = new() { Text = "Remove" };
    readonly TextEdit name = new();
    readonly ComboBoxEdit kind = new(), delimiter = new(), sheets = new(), tables = new(), entities = new();
    readonly ButtonEdit file = new();
    readonly CheckEdit header = new() { Text = "The first row has the column names" };
    readonly MemoEdit connection = new(), query = new(), filter = new();
    readonly TextEdit address = new(), userName = new(), password = new();
    readonly LabelControl open = new() { Text = "Without https others on the network can read the password." };
    readonly SimpleButton connect = new() { Text = "Connect" }, preview = new() { Text = "Preview" };
    readonly SimpleButton ok = new() { Text = "Use this data" }, save = new() { Text = "Save" }, cancel = new() { Text = "Cancel", DialogResult = DialogResult.Cancel };
    readonly GridControl grid = new();
    readonly LabelControl status = new() { AutoSizeMode = LabelAutoSizeMode.None, AutoEllipsis = true };
    readonly TableLayoutPanel top = Rows(), filePanel = Rows(), databasePanel = Rows(), xafPanel = Rows();
    readonly CancellationTokenSource closing = new();
    readonly LabelControl delimiterLabel, sheetsLabel, openLabel;
    bool busy, showing;

    static readonly (string Name, char? Value)[] Delimiters =
        [("Find out", null), ("Semicolon  ;", ';'), ("Comma  ,", ','), ("Tab", '\t'), ("Vertical bar  |", '|')];

    public List<MergeSource> Sources { get; }
    /// <summary>The records of <see cref="Source"/>, after Use this data; null after Save.</summary>
    public DataTable? Records { get; private set; }
    public MergeSource? Source { get; private set; }

    MergeSource? Current => list.SelectedIndex >= 0 ? Sources[list.SelectedIndex] : null;

    public DataSourceForm(IEnumerable<MergeSource> sources, string active)
    {
        Sources = [.. sources];
        Text = "Data sources";
        ClientSize = new Size(940, 620);
        MinimumSize = new Size(760, 480);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = MinimizeBox = MaximizeBox = false;

        foreach (var box in new[] { kind, delimiter, sheets, tables, entities }) box.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        kind.Properties.Items.AddRange(MergeSource.Kinds.Select(k => k.Name).ToArray());
        delimiter.Properties.Items.AddRange(Delimiters.Select(d => d.Name).ToArray());
        sheets.Properties.NullValuePrompt = "The first sheet";
        connection.Height = 52;
        query.Height = 90;
        filter.Height = 72;
        address.Properties.NullValuePrompt = "https://myserver/myapp";
        password.Properties.UseSystemPasswordChar = true;
        entities.Properties.NullValuePrompt = "Open the list to sign in and choose";
        filter.Properties.NullValuePrompt = "City eq 'Delft'\r\nor all options: $filter=City eq 'Delft'&$select=Name,City&$expand=Department";

        Add(filePanel, "File", file);
        delimiterLabel = Add(filePanel, "Separator", delimiter);
        sheetsLabel = Add(filePanel, "Sheet", sheets);
        Add(filePanel, "", header);
        Add(databasePanel, "Connection", connection);
        Add(databasePanel, "", connect);
        Add(databasePanel, "Table", tables);
        Add(databasePanel, "Query", query);
        Add(xafPanel, "Address", address);
        openLabel = Add(xafPanel, "", open);
        Add(xafPanel, "User name", userName);
        Add(xafPanel, "Password", password);
        Add(xafPanel, "Entity", entities);
        Add(xafPanel, "Filter", filter);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 2, RowCount = 7 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var style in new[] { SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent, SizeType.AutoSize })
            layout.RowStyles.Add(new RowStyle(style, 100));
        Add(top, "Name", name);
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
        foreach (var b in new[] { ok, save, cancel, preview, connect, add, remove }) b.MinimumSize = new Size(100, 26);
        buttons.Controls.AddRange([cancel, save, ok]);
        var listButtons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
        listButtons.Controls.AddRange([add, remove]);
        // A row of its own for each: a hidden panel would otherwise let the next ones move up.
        foreach (var (row, control) in new Control[] { top, filePanel, databasePanel, xafPanel, previewRow, grid, buttons }.Index())
        {
            control.Margin = control.Margin with { Left = 12 };
            layout.Controls.Add(control, 1, row);
        }
        layout.Controls.Add(list, 0, 0);
        layout.SetRowSpan(list, 6);
        layout.Controls.Add(listButtons, 0, 6);
        Controls.Add(layout);
        // Only now: this scales what is on the form at this moment.
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        CancelButton = cancel; // no AcceptButton: Enter after typing a name would run a query

        list.SelectedIndexChanged += (_, _) => ShowCurrent();
        add.Click += (_, _) => Add();
        remove.Click += (_, _) => Remove();
        kind.SelectedIndexChanged += (_, _) => { if (!showing) ShowKind(); };
        file.EditValueChanged += (_, _) => { if (!showing) ClearSheets(); };
        // Of another server or user. The choice stays: the address can just have a mistake in it.
        foreach (var edit in new[] { address, userName, password }) edit.EditValueChanged += (_, _) =>
        {
            if (showing) return;
            entities.Properties.Items.Clear();
            grid.DataSource = null; // choosing the same entity again reads nothing
            Tell("");
        };
        address.EditValueChanged += (_, _) => ShowOpen();
        foreach (var edit in new BaseEdit[] { name, kind, file, delimiter, sheets, header, connection, query, address, userName, password, entities, filter }) edit.EditValueChanged += (_, _) => Store();
        file.ButtonClick += (_, _) => Browse();
        connect.Click += async (_, _) => await Run("Connecting...", async cancellation =>
        {
            var names = await Choice().TablesAsync(cancellation);
            cancellation.ThrowIfCancellationRequested();
            tables.Properties.Items.Clear();
            tables.Properties.Items.AddRange(names);
            return $"Connected, {names.Count} tables and views.";
        });
        tables.SelectedIndexChanged += async (_, _) =>
        {
            if (showing || tables.SelectedIndex < 0) return;
            query.Text = $"SELECT * FROM {tables.Text}";
            await Preview();
        };
        preview.Click += async (_, _) => await Preview();
        delimiter.SelectedIndexChanged += async (_, _) => { if (!showing && file.Text.Length > 0) await Preview(); };
        sheets.EditValueChanged += async (_, _) => { if (!showing && sheets.Text.Length > 0) await Preview(); };
        sheets.QueryPopUp += async (_, e) =>
        {
            if (sheets.Properties.Items.Count > 0) return;
            e.Cancel = true; // the file has to be read first
            await Run("Reading the sheets...", async cancellation => { await FillSheets(cancellation); return ""; });
            if (!IsDisposed && sheets.Properties.Items.Count > 0) sheets.ShowPopup();
        };
        entities.EditValueChanged += async (_, _) => { if (!showing && entities.Text.Length > 0) await Preview(); };
        entities.QueryPopUp += async (_, e) =>
        {
            if (entities.Properties.Items.Count > 0) return;
            e.Cancel = true; // signing in comes first
            await Run("Signing in...", async cancellation =>
            {
                var names = await Choice().EntitiesAsync(cancellation);
                cancellation.ThrowIfCancellationRequested();
                entities.Properties.Items.AddRange(names);
                return names.Count == 0 ? "This application has no entities to read." : "";
            });
            if (!IsDisposed && !closing.IsCancellationRequested && entities.Properties.Items.Count > 0) entities.ShowPopup();
        };
        header.CheckedChanged += async (_, _) => { if (!showing && file.Text.Length > 0) await Preview(); };
        ok.Click += async (_, _) =>
        {
            if (!Accept(keepCurrent: true) || Current is not { } choice) return;
            await Run("Reading all records...", async cancellation =>
            {
                var records = await choice.LoadAsync(cancellation: cancellation);
                cancellation.ThrowIfCancellationRequested(); // closed in the meantime
                if (records.Rows.Count == 0) return "There are no records in this data.";
                (Source, Records) = (choice, records);
                DialogResult = DialogResult.OK;
                return "";
            });
        };
        save.Click += (_, _) => { if (Accept(keepCurrent: false)) DialogResult = DialogResult.OK; };

        ShowList(Math.Max(0, Sources.FindIndex(s => s.Name == active)));
        if (Sources.Count == 0) Add();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!e.Cancel) closing.Cancel();
    }

    void ShowList(int select)
    {
        showing = true;
        list.Items.Clear();
        for (var i = 0; i < Sources.Count; i++) list.Items.Add(NameOf(i));
        list.SelectedIndex = Math.Min(select, Sources.Count - 1);
        showing = false;
        ShowCurrent();
    }

    /// <summary>With the name that it gets when the user gives none.</summary>
    string NameOf(int index) => Sources[index].Named(Sources.Where((_, i) => i != index).Select(s => s.Name)).Name;

    void ShowCurrent()
    {
        if (showing) return;
        showing = true;
        var source = Current ?? new();
        name.Text = source.Name;
        kind.SelectedIndex = Array.FindIndex(MergeSource.Kinds, k => k.Kind == source.Kind);
        file.Text = source.FilePath;
        delimiter.SelectedIndex = Math.Max(0, Array.FindIndex(Delimiters, d => d.Value == source.Delimiter));
        header.Checked = source.HasHeader;
        connection.Text = source.ConnectionString;
        query.Text = source.Query;
        (address.Text, userName.Text, password.Text, filter.Text) = (source.Address, source.UserName, source.Password, source.Filter);
        entities.EditValue = source.Entity;
        ShowKind();
        sheets.EditValue = source.Sheet;
        showing = false;
        SetEnabled(true);
        ShowProposal();
    }

    void ShowProposal() => name.Properties.NullValuePrompt = Current == null ? "" : NameOf(list.SelectedIndex);

    void Store()
    {
        if (showing || Current == null) return;
        Sources[list.SelectedIndex] = Choice();
        list.Items[list.SelectedIndex] = NameOf(list.SelectedIndex);
        ShowProposal();
    }

    void Add()
    {
        // The same connection is the likely one for a second query.
        Sources.Add(Current is { } current ? new() { Kind = current.Kind, ConnectionString = current.ConnectionString, Address = current.Address, UserName = current.UserName, Password = current.Password } : new());
        ShowList(Sources.Count - 1);
        name.Focus();
    }

    void Remove()
    {
        if (Current == null) return;
        var index = list.SelectedIndex;
        Sources.RemoveAt(index);
        ShowList(index);
    }

    /// <summary>Drops what was never filled in and gives every source its name. False when two have the same one.</summary>
    bool Accept(bool keepCurrent)
    {
        // Only names that were typed: the others are made to differ.
        bool Same(int i, int j) => Sources[i].Name.Trim() is { Length: > 0 } typed && typed.Equals(Sources[j].Name.Trim(), StringComparison.OrdinalIgnoreCase);
        var twice = Enumerable.Range(0, Sources.Count).FirstOrDefault(i => Enumerable.Range(0, i).Any(j => Same(i, j)), -1);
        if (twice >= 0)
        {
            ShowList(twice);
            Tell($"There is already a source with the name {Sources[twice].Name}.", error: true);
            name.Focus();
            return false;
        }
        var current = list.SelectedIndex;
        for (var i = Sources.Count - 1; i >= 0; i--)
        {
            if (!Sources[i].IsEmpty || keepCurrent && i == current) continue;
            Sources.RemoveAt(i);
            if (i < current) current--;
        }
        for (var i = 0; i < Sources.Count; i++) Sources[i] = Sources[i] with { Name = NameOf(i).Trim() };
        ShowList(Math.Max(0, current));
        return true;
    }

    MergeSource Choice()
    {
        var choice = new MergeSource
        {
            Name = name.Text.Trim(),
            Kind = MergeSource.Kinds[kind.SelectedIndex].Kind,
            FilePath = file.Text.Trim().Trim('"'),
            Delimiter = Delimiters[delimiter.SelectedIndex].Value,
            HasHeader = header.Checked,
            Sheet = sheets.Text,
            ConnectionString = connection.Text.Trim(),
            Query = query.Text.Trim()
        };
        // Not in a source of another kind: there nobody sees that a password is saved with it.
        return choice.Kind != SourceKind.Xaf ? choice
            : choice with { Address = address.Text.Trim(), UserName = userName.Text.Trim(), Password = password.Text, Entity = entities.Text, Filter = filter.Text.Trim() };
    }

    void ShowKind()
    {
        var choice = MergeSource.Kinds[kind.SelectedIndex].Kind;
        var (fromFile, fromXaf) = (choice is SourceKind.Csv or SourceKind.Excel, choice == SourceKind.Xaf);
        (filePanel.Visible, databasePanel.Visible, xafPanel.Visible) = (fromFile, !fromFile && !fromXaf, fromXaf); // reading Visible back gives false until the form is there
        delimiter.Visible = delimiterLabel.Visible = choice == SourceKind.Csv;
        sheets.Visible = sheetsLabel.Visible = choice == SourceKind.Excel;
        file.Properties.NullValuePrompt = choice == SourceKind.Excel ? "Choose an Excel file" : "Choose a .csv or .txt file";
        connection.Properties.NullValuePrompt = choice switch
        {
            SourceKind.SqlServer => "Server=myserver;Database=mydb;Integrated Security=true;TrustServerCertificate=true",
            SourceKind.PostgreSql => "Host=myserver;Database=mydb;Username=me;Password=...",
            _ => @"C:\path\to\file.db"
        };
        // Of the previous source.
        ClearSheets();
        tables.Properties.Items.Clear();
        tables.Text = "";
        entities.Properties.Items.Clear();
        ShowOpen();
        grid.DataSource = null;
        Tell("");
    }

    void ShowOpen() => open.Visible = openLabel.Visible = XafApi.IsOpen(address.Text); // with the empty label in front, or its row stays

    void ClearSheets()
    {
        sheets.Properties.Items.Clear();
        sheets.EditValue = "";
    }

    async Task FillSheets(CancellationToken cancellation)
    {
        var path = Choice().FilePath;
        var names = await Task.Run(() => ExcelFile.Sheets(path), cancellation);
        cancellation.ThrowIfCancellationRequested();
        sheets.Properties.Items.AddRange(names);
    }

    void Tell(string text, bool error = false)
    {
        status.Text = status.ToolTip = text;
        status.Appearance.ForeColor = error ? DevExpress.LookAndFeel.DXSkinColors.ForeColors.Critical : Color.Empty;
    }

    async void Browse()
    {
        using var dialog = new XtraOpenFileDialog { Filter = Choice().Kind == SourceKind.Excel ? Sheets.SheetForm.Filter : "Text files|*.csv;*.txt;*.tsv|All files|*.*" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        file.Text = dialog.FileName;
        await Preview();
    }

    Task Preview() => Run("Reading...", async cancellation =>
    {
        grid.DataSource = null; // not the old records next to a new error
        var records = await Choice().LoadAsync(PreviewRows, cancellation);
        cancellation.ThrowIfCancellationRequested();
        if (Choice().Kind == SourceKind.Excel && sheets.Properties.Items.Count == 0) await FillSheets(cancellation);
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
        Tell(doing);
        var focused = ActiveControl;
        SetEnabled(false); // the choices too: a change while reading would not be in the preview
        try { Tell(await action(closing.Token)); }
        catch (Exception e)
        {
            if (IsDisposed || closing.IsCancellationRequested) return;
            Tell(e.Message.ReplaceLineEndings(" "), error: true);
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
        foreach (var control in new Control[] { list, add, save }) control.Enabled = enabled;
        foreach (var control in new Control[] { ok, preview, remove, top, filePanel, databasePanel, xafPanel }) control.Enabled = enabled && Current != null;
    }

    static TableLayoutPanel Rows()
    {
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return panel;
    }

    static LabelControl Add(TableLayoutPanel panel, string caption, Control control)
    {
        var label = new LabelControl { Text = caption, Margin = new Padding(3, 7, 3, 3) };
        panel.Controls.Add(label, 0, panel.RowCount);
        if (control is not SimpleButton) control.Dock = DockStyle.Fill;
        panel.Controls.Add(control, 1, panel.RowCount++);
        return label;
    }
}
