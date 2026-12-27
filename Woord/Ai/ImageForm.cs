using DevExpress.LookAndFeel;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;

namespace Woord.Ai;

/// <summary>A picture, with the description it was made from.</summary>
public sealed record MadeImage(byte[] Data, string Description);

/// <summary>
/// Shows the description that the chat wrote. Nothing goes to the provider of the image model before the user presses Make, and
/// then exactly what is in the box.
/// </summary>
public sealed class ImageForm : XtraForm
{
    internal readonly MemoEdit description = new() { Dock = DockStyle.Fill };
    internal readonly ComboBoxEdit shape = new() { Width = 140 };
    internal readonly SimpleButton insert = new() { Text = "Insert", Enabled = false }, make = new() { Text = "Make" }, cancel = new() { Text = "Cancel", DialogResult = DialogResult.Cancel };
    internal readonly LabelControl status = Line();
    readonly LabelControl caption = Line();
    readonly PictureEdit picture = new() { Dock = DockStyle.Fill };
    readonly Func<string, ImageShape, CancellationToken, Task<byte[]>> maker;
    CancellationTokenSource? running;

    /// <summary>The picture on show.</summary>
    MadeImage? made;

    /// <summary>What the user chose to insert.</summary>
    public MadeImage? Result { get; private set; }

    public ImageForm(string text, ImageShape shape, string model, Func<string, ImageShape, CancellationToken, Task<byte[]>> maker)
    {
        this.maker = maker;
        Text = "Make an image";
        ClientSize = new Size(620, 600);
        MinimumSize = new Size(460, 440);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = MinimizeBox = false;

        picture.Properties.SizeMode = PictureSizeMode.Squeeze;
        picture.Properties.ShowMenu = false;
        picture.Properties.ReadOnly = true;
        picture.Properties.NullText = "No picture yet";
        picture.TabStop = false;
        // Written by the model after reading text of others, so what cannot be seen has to show.
        description.Text = ApprovalForm.OneLine(text);
        description.Properties.ScrollBars = ScrollBars.Vertical;
        description.EditValueChanged += (_, _) => Count();
        this.shape.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        this.shape.Properties.Items.AddRange(Enum.GetNames<ImageShape>());
        this.shape.SelectedIndex = (int)shape;
        Tell($"Make sends the description to {model}.");

        insert.Click += (_, _) => { Result = made; DialogResult = DialogResult.OK; };
        make.Click += async (_, _) => { if (running == null) await Make(); else Stop(); };
        // No default button: this window can appear while the user is typing.
        CancelButton = cancel;

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Margin = new Padding(0, 8, 0, 0) };
        foreach (var button in new[] { cancel, make, insert })
        {
            button.MinimumSize = new Size(90, 26);
            buttons.Controls.Add(button);
        }
        var choice = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 0) };
        choice.Controls.AddRange([new LabelControl { Text = "Shape", Margin = new Padding(0, 6, 8, 0) }, this.shape]);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(12) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var (control, style) in new (Control, RowStyle)[]
        {
            (picture, new(SizeType.Percent, 100)), (caption, new(SizeType.Absolute, 26)), (description, new(SizeType.Absolute, 110)),
            (choice, new(SizeType.Absolute, 42)), (status, new(SizeType.Absolute, 44)), (buttons, new())
        })
        {
            layout.RowStyles.Add(style);
            layout.Controls.Add(control);
        }
        Controls.Add(layout);
        // Only now: this scales what is on the form at this moment.
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        ActiveControl = description;
        // Or the first key that the user types would replace all of it. And reading starts at the beginning.
        void Start()
        {
            description.Select(0, 0);
            description.ScrollToCaret();
        }
        description.Enter += (_, _) => Start();
        Shown += (_, _) => Start();
        Count();
    }

    static LabelControl Line()
    {
        var label = new LabelControl { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, AutoEllipsis = true, AllowHtmlString = false, UseMnemonic = false };
        label.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        label.Appearance.Options.UseTextOptions = true;
        return label;
    }

    /// <summary>So that nobody misses that there is more than the box shows.</summary>
    void Count() => caption.Text = $"Description, {description.Text.Length:n0} characters";

    async Task Make()
    {
        var (text, form) = (description.Text.Trim(), (ImageShape)shape.SelectedIndex); // as they are now: the user can go on typing
        if (text.Length == 0)
        {
            Tell("Fill in what the picture has to show.", error: true);
            return;
        }
        using var cancellation = running = new CancellationTokenSource();
        insert.Enabled = false;
        make.Text = "Stop";
        Tell("Making the picture. This can take a minute or two.");
        try
        {
            var data = await maker(text, form, cancellation.Token);
            if (IsDisposed || running != cancellation) return; // stopped, and maybe another one is on its way
            var old = picture.Image;
            picture.Image = ImageMaker.Load(data);
            old?.Dispose();
            made = new(data, text);
            Tell("");
        }
        catch (Exception e)
        {
            if (IsDisposed || running != cancellation) return;
            Tell(e.Message, error: true);
        }
        Ready();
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
        insert.Enabled = made != null;
        make.Text = made == null ? "Make" : "Again";
    }

    void Tell(string text, bool error = false)
    {
        status.Text = status.ToolTip = text;
        status.Appearance.ForeColor = error ? DXSkinColors.ForeColors.Critical : Color.Empty;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        var cancellation = running;
        running = null;
        cancellation?.Cancel();
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) picture.Image?.Dispose();
        base.Dispose(disposing);
    }

    /// <summary>Closes by itself when the chat is stopped from outside, such as when Windows shuts down.</summary>
    public static MadeImage? Ask(IWin32Window owner, string text, ImageShape shape, AiProfile profile, CancellationToken cancellation)
    {
        using var form = new ImageForm(text, shape, profile.Name, (d, s, c) => ImageMaker.MakeAsync(profile, d, s, c));
        form.CloseWhen(cancellation);
        return form.ShowDialog(owner) == DialogResult.OK ? form.Result : null;
    }

    internal void CloseWhen(CancellationToken cancellation) =>
        Shown += (_, _) =>
        {
            var registration = cancellation.Register(() => { if (IsHandleCreated) BeginInvoke(Close); });
            FormClosed += (_, _) => registration.Dispose();
        };
}
