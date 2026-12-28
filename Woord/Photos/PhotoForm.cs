using System.Diagnostics;
using DevExpress.LookAndFeel;
using DevExpress.XtraBars.Ribbon;
using DevExpress.XtraBars.Ribbon.Gallery;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;

namespace Woord.Photos;

/// <summary>Searches for a photo on the web. Nothing goes out before the user presses Search, and then exactly what is in the box.</summary>
public sealed class PhotoForm : XtraForm
{
    internal readonly TextEdit query = new() { Dock = DockStyle.Fill };
    internal readonly SimpleButton search = new() { Text = "Search" }, more = new() { Text = "More", Enabled = false }, insert = new() { Text = "Insert", Enabled = false }, cancel = new() { Text = "Cancel" };
    internal readonly GalleryControl gallery = new() { Dock = DockStyle.Fill };
    internal readonly LabelControl status = Line(), about = Line();
    internal readonly HyperlinkLabelControl page = new() { Text = "Open its page", Visible = false, Margin = new Padding(8, 3, 0, 0) };
    readonly GalleryItemGroup items = new();
    readonly List<Bitmap> thumbnails = [];
    readonly Openverse openverse;
    readonly Size tile;
    CancellationTokenSource? running; // a search or a photo
    CancellationTokenSource showing = new(); // the thumbnails of the search on show
    string searched = "";
    int pages;
    bool anyMore;

    /// <summary>What the user chose to insert.</summary>
    public (Photo Photo, byte[] Data, bool Resized)? Result { get; private set; }

    Photo? Chosen => gallery.Gallery.GetCheckedItems() is [{ Tag: Photo photo }, ..] ? photo : null;

    public PhotoForm(Openverse openverse)
    {
        this.openverse = openverse;
        Text = "Web photo";
        ClientSize = new Size(860, 640);
        MinimumSize = new Size(560, 440);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = MinimizeBox = false;

        query.Properties.NullValuePrompt = "What should be in the photo? English words find the most";
        tile = new Size(LogicalToDeviceUnits(180), LogicalToDeviceUnits(130));
        gallery.Gallery.ItemCheckMode = ItemCheckMode.SingleRadio;
        gallery.Gallery.ShowGroupCaption = false;
        gallery.Gallery.ShowItemText = true;
        gallery.Gallery.FixedImageSize = true;
        gallery.Gallery.ImageSize = tile;
        gallery.Gallery.ItemImageLayout = DevExpress.Utils.Drawing.ImageLayoutMode.ZoomInside;
        gallery.Gallery.ItemAutoSizeMode = GalleryItemAutoSizeMode.None;
        gallery.Gallery.ItemSize = new Size(tile.Width + LogicalToDeviceUnits(12), tile.Height + LogicalToDeviceUnits(36));
        gallery.Gallery.Groups.Add(items);
        Tell($"Openverse allows {Openverse.DailySearches} searches a day. More counts as one too.");

        search.Click += async (_, _) => await Search(query.Text.Trim(), 1);
        more.Click += async (_, _) => await Search(searched, pages + 1);
        insert.Click += async (_, _) => await Insert();
        // Enter searches in the box, and inserts among the photos.
        query.Enter += (_, _) => AcceptButton = search;
        gallery.Enter += (_, _) => AcceptButton = insert;
        gallery.Gallery.ItemCheckedChanged += (_, _) => ShowChosen();
        gallery.Gallery.ItemDoubleClick += async (_, _) => await Insert();
        page.HyperlinkClick += (_, _) =>
        {
            if (Chosen?.Page is not { } address) return;
            try { Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception e) { Tell(e.Message, error: true); }
        };

        var top = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true, Margin = Padding.Empty };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        top.ColumnStyles.Add(new ColumnStyle());
        top.Controls.Add(query);
        top.Controls.Add(search);
        var chosen = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
        chosen.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        chosen.ColumnStyles.Add(new ColumnStyle());
        chosen.Controls.Add(about);
        chosen.Controls.Add(page);
        // The terms of Openverse ask for this.
        var notice = Line();
        notice.Text = "Made using Openverse, but not endorsed or certified by Openverse. Openverse does not check the licences: look at the page of the photo.";
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Margin = new Padding(0, 6, 0, 0) };
        foreach (var button in new[] { search, more, insert, cancel }) button.MinimumSize = new Size(90, 26);
        buttons.Controls.AddRange([cancel, insert, more]);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(12) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var (control, style) in new (Control, RowStyle)[]
        {
            (top, new()), (gallery, new(SizeType.Percent, 100)), (chosen, new(SizeType.Absolute, 44)), (status, new(SizeType.Absolute, 36)), (notice, new(SizeType.Absolute, 36)), (buttons, new())
        })
        {
            layout.RowStyles.Add(style);
            layout.Controls.Add(control);
        }
        Controls.Add(layout);
        // Only now: this scales what is on the form at this moment.
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        AcceptButton = search;
        CancelButton = cancel;
        cancel.DialogResult = DialogResult.None; // set by the line above, but while something runs it only stops that
        cancel.Click += (_, _) => { if (running == null) DialogResult = DialogResult.Cancel; else running.Cancel(); };
        ActiveControl = query;
    }

    static LabelControl Line()
    {
        var label = new LabelControl { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, AutoEllipsis = true, AllowHtmlString = false, UseMnemonic = false };
        label.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        label.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Top;
        label.Appearance.Options.UseTextOptions = true;
        return label;
    }

    void Tell(string text, bool error = false)
    {
        status.Text = status.ToolTip = text;
        status.Appearance.ForeColor = error ? DXSkinColors.ForeColors.Critical : Color.Empty;
    }

    void ShowChosen()
    {
        about.Text = about.ToolTip = Chosen is { } photo ? $"{photo}{(photo.Width > 0 ? $"\n{photo.Width} x {photo.Height} pixels" : "")}" : "";
        page.Visible = Chosen?.Page != null;
        insert.Enabled = Chosen != null && running == null;
    }

    /// <summary>One thing at a time. An error leaves everything as it was: a search is too scarce to lose its photos.</summary>
    async Task Run(string doing, Func<CancellationToken, Task<string>> action)
    {
        if (running != null) return;
        using var cancellation = running = new CancellationTokenSource();
        void Enable(bool enabled)
        {
            search.Enabled = enabled; // the box and the photos stay as they are, or Enter would go to Stop
            more.Enabled = enabled && anyMore;
            insert.Enabled = enabled && Chosen != null;
        }
        Enable(false);
        cancel.Text = "Stop";
        Tell(doing);
        var (text, error) = ("", false);
        try { text = await action(cancellation.Token); }
        catch (OperationCanceledException) { text = "Stopped."; }
        catch (Exception e) { (text, error) = (e.Message, true); }
        running = null;
        if (IsDisposed || Result != null) return;
        cancel.Text = "Cancel";
        Enable(true);
        if (ActiveControl == cancel) gallery.Focus(); // it was Stop, and now it would close the window
        Tell(text, error);
    }

    Task Search(string text, int number) => text.Length == 0 ? Task.CompletedTask : Run("Searching...", async cancellation =>
    {
        var found = await openverse.SearchAsync(text, number, cancellation);
        cancellation.ThrowIfCancellationRequested();
        if (number == 1) Clear();
        (searched, pages, anyMore) = (text, number, found.More && found.Left != 0);
        var added = found.Photos.Select(p => new GalleryItem { Caption = p.Title.Length > 0 ? p.Title : "Photo", Hint = p.ToString(), Tag = p }).ToArray();
        gallery.Gallery.BeginUpdate();
        items.Items.AddRange(added);
        gallery.Gallery.EndUpdate();
        _ = ShowThumbnails(added, showing.Token);
        if (added.Length > 0) gallery.Focus(); // another Enter would use up another search
        var left = found.Left is { } n ? $" Searches left today: {n}." : "";
        return (items.Items.Count == 0 ? "Nothing found. Try other words, in English." : $"{items.Items.Count} photos.") + left;
    });

    async Task ShowThumbnails(GalleryItem[] added, CancellationToken cancellation)
    {
        using var few = new SemaphoreSlim(4);
        await Task.WhenAll(added.Select(async item =>
        {
            try
            {
                await few.WaitAsync(cancellation);
                Bitmap? image;
                try { image = await openverse.ThumbnailAsync((Photo)item.Tag, tile, cancellation); }
                finally { few.Release(); }
                if (cancellation.IsCancellationRequested) { image?.Dispose(); return; }
                if (image == null)
                {
                    item.Caption = $"No preview: {item.Caption}"; // Openverse often has none of Wikimedia, and the site itself is only asked for the photo that is chosen
                    return;
                }
                thumbnails.Add(image); // the gallery does not dispose of them
                item.ImageOptions.Image = image;
            }
            catch (OperationCanceledException) { } // of an older search, or the window is gone
        }));
    }

    void Clear()
    {
        showing.Cancel();
        showing.Dispose();
        showing = new();
        items.Items.Clear();
        foreach (var image in thumbnails) image.Dispose();
        thumbnails.Clear();
        ShowChosen();
    }

    Task Insert() => Chosen is not { } photo ? Task.CompletedTask : Run("Getting the photo...", async cancellation =>
    {
        var (data, resized) = await openverse.PictureAsync(photo, cancellation);
        cancellation.ThrowIfCancellationRequested();
        Result = (photo, data, resized);
        DialogResult = DialogResult.OK;
        return "";
    });

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        running?.Cancel();
        showing.Cancel();
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        foreach (var image in thumbnails) image.Dispose();
        thumbnails.Clear();
    }
}
