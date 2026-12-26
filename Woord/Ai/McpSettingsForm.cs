using DevExpress.LookAndFeel;
using DevExpress.XtraEditors;

namespace Woord.Ai;

/// <summary>The MCP servers whose tools the chat may use.</summary>
public sealed class McpSettingsForm : XtraForm
{
    readonly CheckedListBoxControl list = new() { Dock = DockStyle.Fill };
    readonly SimpleButton add = new() { Text = "Add" }, remove = new() { Text = "Remove" }, test = new() { Text = "Test" };
    readonly SimpleButton ok = new() { Text = "OK" }, cancel = new() { Text = "Cancel", DialogResult = DialogResult.Cancel };
    readonly TextEdit name = new(), target = new();
    readonly MemoEdit variables = new() { Height = 80 };
    readonly LabelControl status = new() { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, AutoEllipsis = true };
    readonly TableLayoutPanel fields = new() { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(12, 0, 0, 0) };
    readonly CancellationTokenSource closing = new();
    readonly McpConnections mcp;
    bool showing;

    public List<McpServerSettings> Servers { get; }
    McpServerSettings? Current => list.SelectedIndex >= 0 ? Servers[list.SelectedIndex] : null;

    public McpSettingsForm(IEnumerable<McpServerSettings> servers, McpConnections mcp)
    {
        this.mcp = mcp;
        Servers = [.. servers];
        Text = "MCP servers";
        ClientSize = new Size(760, 380);
        MinimumSize = new Size(640, 360);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = MinimizeBox = MaximizeBox = false;

        name.Properties.NullValuePrompt = "For example: files";
        target.Properties.NullValuePrompt = @"npx -y @modelcontextprotocol/server-filesystem C:\Docs   or   https://example.com/mcp";
        variables.Properties.NullValuePrompt = "NAME=value, one on each line: environment variables for a command, headers for an address";
        status.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        status.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Top;
        status.Appearance.Options.UseTextOptions = true;

        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var (row, (caption, control)) in new (string, Control)[]
            { ("Name", name), ("Command or address", target), ("Variables", variables), ("", test), ("", status) }.Index())
        {
            fields.RowStyles.Add(control == status ? new RowStyle(SizeType.Percent, 100) : new RowStyle());
            fields.Controls.Add(new LabelControl { Text = caption, Margin = new Padding(3, 7, 3, 3) }, 0, row);
            fields.Controls.Add(control, 1, row);
            if (control is not SimpleButton) control.Dock = DockStyle.Fill;
        }

        foreach (var button in new[] { add, remove, test, ok, cancel }) button.MinimumSize = new Size(90, 26);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Padding = new Padding(12) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle());
        layout.Controls.Add(list, 0, 0);
        layout.Controls.Add(fields, 1, 0);
        layout.Controls.Add(Buttons(FlowDirection.LeftToRight, add, remove), 0, 1);
        layout.Controls.Add(Buttons(FlowDirection.RightToLeft, cancel, ok), 1, 1);
        Controls.Add(layout);
        // Only now: this scales what is on the form at this moment.
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        CancelButton = cancel;

        list.SelectedIndexChanged += (_, _) => ShowCurrent();
        list.ItemCheck += (_, e) => { if (!showing) Servers[e.Index] = Servers[e.Index] with { Enabled = e.State == CheckState.Checked }; };
        add.Click += (_, _) => { Servers.Add(new()); ShowList(Servers.Count - 1); name.Focus(); };
        remove.Click += (_, _) =>
        {
            if (Current == null) return;
            var index = list.SelectedIndex;
            Servers.RemoveAt(index);
            ShowList(index);
        };
        foreach (var edit in new BaseEdit[] { name, target, variables }) edit.EditValueChanged += (_, _) => Store();
        test.Click += async (_, _) => await Test();
        ok.Click += (_, _) => Accept();
        ShowList(0);
        if (Servers.Count == 0) Tell("Tools of MCP servers let the chat look things up outside the document. Woord asks before each use.");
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
        foreach (var server in Servers) list.Items.Add(server.Name == "" ? "New server" : server.Name, server.Enabled);
        list.SelectedIndex = Math.Min(select, Servers.Count - 1);
        showing = false;
        ShowCurrent();
    }

    void ShowCurrent()
    {
        if (showing) return;
        showing = true;
        fields.Enabled = remove.Enabled = Current != null;
        (name.Text, target.Text, variables.Text) = (Current?.Name ?? "", Current?.Target ?? "", Current?.Variables.ReplaceLineEndings() ?? "");
        showing = false;
        Tell("");
    }

    void Store()
    {
        if (showing || Current is not { } current) return;
        Servers[list.SelectedIndex] = current with { Name = name.Text.Trim(), Target = target.Text.Trim(), Variables = variables.Text.ReplaceLineEndings("\n").Trim() };
        list.Items[list.SelectedIndex].Description = name.Text.Trim() == "" ? "New server" : name.Text.Trim();
    }

    async Task Test()
    {
        if (Current is not { } current) return;
        if (current.Problem() is { } problem) { Tell(problem, error: true); return; }
        test.Enabled = false;
        Tell("Connecting...");
        try
        {
            var tools = await Task.Run(() => mcp.TryAsync(current, closing.Token));
            if (!IsDisposed) Tell(Current != current ? "" : tools.Count == 0 ? "Connected, but this server has no tools." : $"Connected, {tools.Count} tools: {string.Join(", ", tools)}");
        }
        catch (Exception e) { if (!IsDisposed && !closing.IsCancellationRequested) Tell(Current == current ? e.Message : "", error: true); }
        finally { if (!IsDisposed) test.Enabled = true; }
    }

    void Accept()
    {
        for (var i = 0; i < Servers.Count; i++)
        {
            var problem = Servers[i].Problem()
                ?? (Servers.FindIndex(s => s.Prefix.Equals(Servers[i].Prefix, StringComparison.OrdinalIgnoreCase)) < i ? "Another server already has this name." : null);
            if (problem == null) continue;
            list.SelectedIndex = i;
            Tell(problem, error: true);
            return;
        }
        DialogResult = DialogResult.OK;
    }

    void Tell(string text, bool error = false)
    {
        status.Text = status.ToolTip = text;
        status.Appearance.ForeColor = error ? DXSkinColors.ForeColors.Critical : Color.Empty;
    }

    static FlowLayoutPanel Buttons(FlowDirection direction, params SimpleButton[] buttons)
    {
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = direction, Margin = new Padding(0, 8, 0, 0) };
        panel.Controls.AddRange(buttons);
        return panel;
    }
}
