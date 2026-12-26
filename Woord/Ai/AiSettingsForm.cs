using DevExpress.LookAndFeel;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using LlmTornado.Code;

namespace Woord.Ai;

/// <summary>The models Woord can use, each with its provider and key.</summary>
public sealed class AiSettingsForm : XtraForm
{
    readonly ListBoxControl list = new() { Dock = DockStyle.Fill };
    readonly SimpleButton add = new() { Text = "Add" }, remove = new() { Text = "Remove" }, models = new() { Text = "Get models" };
    readonly SimpleButton ok = new() { Text = "OK" }, cancel = new() { Text = "Cancel", DialogResult = DialogResult.Cancel };
    readonly ComboBoxEdit provider = new(), model = new();
    readonly TextEdit key = new(), address = new();
    readonly LabelControl status = new() { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, AutoEllipsis = true };
    readonly LabelControl addressCaption = Caption("Address");
    readonly TableLayoutPanel fields = new() { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(12, 0, 0, 0) };
    readonly CancellationTokenSource closing = new();
    bool showing;

    public List<AiProfile> Profiles { get; }
    AiProfile? Current => list.SelectedIndex >= 0 ? Profiles[list.SelectedIndex] : null;

    /// <summary>The model that was selected at the end is the one to use.</summary>
    public string Active => Current?.Name ?? "";

    public AiSettingsForm(IEnumerable<AiProfile> profiles, string active)
    {
        Profiles = [.. profiles.Select(p => p.Copy())];
        Text = "AI models";
        ClientSize = new Size(720, 340);
        MinimumSize = new Size(600, 340);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = MinimizeBox = MaximizeBox = false;

        provider.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        provider.Properties.Items.AddRange(AiProfile.Providers.Select(p => p.Name).ToArray());
        model.Properties.NullValuePrompt = "Type a name, or fill in the key and use Get models";
        key.Properties.UseSystemPasswordChar = true;
        address.Properties.NullValuePrompt = "http://localhost:11434/v1";

        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var (row, (caption, control)) in new (Control, Control)[]
            { (Caption("Provider"), provider), (addressCaption, address), (Caption("API key"), key), (Caption(""), models), (Caption("Model"), model), (Caption(""), status) }.Index())
        {
            fields.RowStyles.Add(control == status ? new RowStyle(SizeType.Percent, 100) : new RowStyle());
            fields.Controls.Add(caption, 0, row);
            fields.Controls.Add(control, 1, row);
            if (control is not SimpleButton) control.Dock = DockStyle.Fill;
        }
        status.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        status.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Top;
        status.Appearance.Options.UseTextOptions = true;

        foreach (var button in new[] { add, remove, models, ok, cancel }) button.MinimumSize = new Size(90, 26);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Padding = new Padding(12) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 230));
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
        AcceptButton = ok;
        CancelButton = cancel;

        list.SelectedIndexChanged += (_, _) => ShowCurrent();
        add.Click += (_, _) => Add();
        remove.Click += (_, _) => Remove();
        provider.SelectedIndexChanged += (_, _) => {
            model.Properties.Items.Clear();
            Store();
            if (!showing) model.Text = key.Text = ""; // a key never goes to another provider
            ShowAddress();
        };
        foreach (var edit in new BaseEdit[] { model, key, address }) edit.EditValueChanged += (_, _) => Store();
        models.Click += async (_, _) => await GetModels();
        ok.Click += (_, _) => Accept();

        ShowList(Math.Max(0, Profiles.FindIndex(p => p.Name == active)));
        if (Profiles.Count == 0) Add();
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
        list.Items.AddRange(Profiles.Select(p => p.Name).ToArray());
        list.SelectedIndex = Math.Min(select, Profiles.Count - 1);
        showing = false;
        ShowCurrent();
    }

    void ShowCurrent()
    {
        if (showing) return;
        showing = true;
        fields.Enabled = remove.Enabled = Current != null;
        provider.SelectedIndex = Array.FindIndex(AiProfile.Providers, p => p.Provider == Current?.Provider);
        model.Properties.Items.Clear();
        (model.Text, key.Text, address.Text) = (Current?.Model ?? "", Current?.ApiKey ?? "", Current?.BaseUrl ?? "");
        showing = false;
        ShowAddress();
        Tell("");
    }

    void ShowAddress()
    {
        address.Visible = addressCaption.Visible = Current?.Provider == LLmProviders.Custom;
        key.Properties.NullValuePrompt = Current?.Provider == LLmProviders.Custom ? "Only if the server asks for one" : "";
    }

    void Store()
    {
        if (showing || Current is not { } current) return;
        current.Provider = AiProfile.Providers[provider.SelectedIndex].Provider;
        (current.Model, current.ApiKey, current.BaseUrl) = (model.Text.Trim(), key.Text.Trim(), address.Text.Trim());
        list.Items[list.SelectedIndex] = current.Name;
    }

    void Add()
    {
        // The same key as before is the likely one for a second model.
        Profiles.Add(Current is { } current ? new() { Provider = current.Provider, ApiKey = current.ApiKey, BaseUrl = current.BaseUrl } : new());
        ShowList(Profiles.Count - 1);
        provider.Focus();
    }

    void Remove()
    {
        if (Current is not { } current) return;
        var index = list.SelectedIndex;
        Profiles.Remove(current);
        ShowList(index);
    }

    async Task GetModels()
    {
        if (Current is not { } current) return;
        if (current.Problem(needModel: false) is { } problem) { Tell(problem, error: true); return; }
        models.Enabled = false;
        Tell("Asking the provider...");
        try
        {
            var names = await current.Copy().ModelsAsync(closing.Token);
            if (IsDisposed || Current != current) return;
            model.Properties.Items.Clear();
            model.Properties.Items.AddRange(names);
            Tell(names.Length == 0 ? "Connected, but the provider lists no models. Type the name." : $"Connected, {names.Length} models. Choose one from the list.");
            if (names.Length > 0) { model.Focus(); model.ShowPopup(); }
        }
        catch (Exception e) { if (!IsDisposed && !closing.IsCancellationRequested && Current == current) Tell(e.Message, error: true); }
        finally { if (!IsDisposed) models.Enabled = true; }
    }

    void Accept()
    {
        for (var i = 0; i < Profiles.Count; i++)
        {
            var problem = Profiles[i].Problem() ?? (Profiles.FindIndex(p => p.Name == Profiles[i].Name) < i ? "This model is already in the list." : null);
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

    static LabelControl Caption(string text) => new() { Text = text, Margin = new Padding(3, 7, 3, 3) };

    static FlowLayoutPanel Buttons(FlowDirection direction, params SimpleButton[] buttons)
    {
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = direction, Margin = new Padding(0, 8, 0, 0) };
        panel.Controls.AddRange(buttons);
        return panel;
    }
}
