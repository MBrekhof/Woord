using DevExpress.LookAndFeel;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;

namespace Woord.Ai;

/// <summary>The model that makes pictures. Apart from the chat models, because it cannot chat.</summary>
public sealed class ImageSettingsForm : XtraForm
{
    internal readonly ComboBoxEdit provider = new(), model = new();
    internal readonly TextEdit key = new();
    internal readonly SimpleButton ok = new() { Text = "OK" };
    readonly SimpleButton cancel = new() { Text = "Cancel", DialogResult = DialogResult.Cancel };
    internal readonly LabelControl status = new() { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
    readonly AiProfile[] chat;

    /// <summary>What was filled in; null when there is no key, so that there is no image model.</summary>
    public AiProfile? Profile { get; private set; }

    public ImageSettingsForm(AiProfile? current, IEnumerable<AiProfile> chat)
    {
        this.chat = [.. chat];
        Text = "Image model";
        ClientSize = new Size(500, 210);
        MinimumSize = new Size(420, 240);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = MinimizeBox = MaximizeBox = false;

        provider.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        provider.Properties.Items.AddRange(ImageMaker.Models.Select(m => AiProfile.Providers.First(p => p.Provider == m.Provider).Name).ToArray());
        key.Properties.UseSystemPasswordChar = true;
        status.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        status.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Top;
        status.Appearance.Options.UseTextOptions = true;
        status.Text = "The chat uses this model when you ask it for a picture. The provider charges for every picture. Without a key there is no image model.";

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(12) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var (row, (caption, control)) in new (string, Control)[] { ("Provider", provider), ("API key", key), ("Model", model), ("", status) }.Index())
        {
            layout.RowStyles.Add(control == status ? new RowStyle(SizeType.Percent, 100) : new RowStyle());
            layout.Controls.Add(new LabelControl { Text = caption, Margin = new Padding(3, 7, 3, 3) }, 0, row);
            layout.Controls.Add(control, 1, row);
            control.Dock = DockStyle.Fill;
        }
        status.Margin = new Padding(3, 7, 3, 3);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        foreach (var button in new[] { cancel, ok })
        {
            button.MinimumSize = new Size(90, 26);
            buttons.Controls.Add(button);
        }
        layout.RowStyles.Add(new RowStyle());
        layout.Controls.Add(buttons, 0, 4);
        layout.SetColumnSpan(buttons, 2);
        Controls.Add(layout);
        // Only now: this scales what is on the form at this moment.
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        AcceptButton = ok;
        CancelButton = cancel;

        provider.SelectedIndexChanged += (_, _) => ShowProvider();
        ok.Click += (_, _) => Accept();
        var known = Array.FindIndex(ImageMaker.Models, m => m.Provider == current?.Provider);
        provider.SelectedIndex = Math.Max(0, known);
        if (known >= 0) (key.Text, model.Text) = (current!.ApiKey, current.Model);
    }

    /// <summary>A key never goes to another provider; that of a chat model of the same one is the likely one.</summary>
    void ShowProvider()
    {
        var (chosen, models) = ImageMaker.Models[provider.SelectedIndex];
        model.Properties.Items.Clear();
        model.Properties.Items.AddRange(models);
        model.Text = models[0];
        key.Text = Array.Find(chat, p => p.Provider == chosen)?.ApiKey ?? "";
    }

    void Accept()
    {
        var profile = new AiProfile { Provider = ImageMaker.Models[provider.SelectedIndex].Provider, ApiKey = key.Text.Trim(), Model = model.Text.Trim() };
        if (profile.ApiKey.Length > 0 && ImageMaker.Problem(profile) is { } problem)
        {
            status.Text = problem;
            status.Appearance.ForeColor = DXSkinColors.ForeColors.Critical;
            return;
        }
        Profile = profile.ApiKey.Length > 0 ? profile : null;
        DialogResult = DialogResult.OK;
    }
}
