using System.Data;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;

namespace Woord.MailMerge;

/// <summary>Asks for the folder, file name pattern and format of a merge to separate files.</summary>
public sealed class FilePerRecordForm : XtraForm
{
    readonly ButtonEdit folder = new();
    readonly ComboBoxEdit pattern = new(), column = new(), format = new();
    readonly LabelControl example = new() { AutoSizeMode = LabelAutoSizeMode.None, AutoEllipsis = true };

    public string Folder => folder.Text.Trim();
    public string Pattern => pattern.Text;
    public string Extension => format.SelectedIndex == 0 ? ".pdf" : ".docx";

    public FilePerRecordForm(DataTable records, string lastPattern)
    {
        Text = $"One file for each of the {records.Rows.Count} records";
        ClientSize = new Size(520, 220);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = MinimizeBox = MaximizeBox = false;

        format.Properties.Items.AddRange(new[] { "PDF", "Word document" });
        column.Properties.Items.AddRange(records.Columns.Cast<DataColumn>().Select(c => c.ColumnName).ToArray());
        format.Properties.TextEditStyle = column.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        column.Properties.NullValuePrompt = "Add a field to the name";
        folder.Text = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        format.SelectedIndex = 0;

        var ok = new SimpleButton { Text = "Save files", MinimumSize = new Size(100, 26) };
        var cancel = new SimpleButton { Text = "Cancel", DialogResult = DialogResult.Cancel, MinimumSize = new Size(100, 26) };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 2 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var (caption, control) in new (string, Control)[] { ("Folder", folder), ("File name", pattern), ("", column), ("Format", format), ("Example", example) })
        {
            layout.Controls.Add(new LabelControl { Text = caption, Margin = new Padding(3, 7, 3, 3) });
            control.Dock = DockStyle.Fill;
            layout.Controls.Add(control);
        }
        example.Margin = new Padding(3, 7, 3, 3);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(9) };
        buttons.Controls.AddRange([cancel, ok]);
        Controls.Add(layout);
        Controls.Add(buttons);
        // Only now: this scales what is on the form at this moment.
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        AcceptButton = ok;
        CancelButton = cancel;

        void ShowExample() => example.Text = MergeOutput.FileName(Pattern, records.Rows[0], 0) + Extension;
        pattern.EditValueChanged += (_, _) => ShowExample();
        format.SelectedIndexChanged += (_, _) => ShowExample();
        column.SelectedIndexChanged += (_, _) =>
        {
            if (column.SelectedIndex < 0) return;
            pattern.Text += $"{{{column.Text}}}";
            column.SelectedIndex = -1;
        };
        // A pattern from other data would print its {Names} literally.
        var known = System.Text.RegularExpressions.Regex.Matches(lastPattern, @"\{([^{}]+)\}").All(m => records.Columns.Contains(m.Groups[1].Value));
        pattern.Text = known && lastPattern.Length > 0 ? lastPattern : $"Letter {{{records.Columns[0].ColumnName}}}";
        folder.ButtonClick += (_, _) =>
        {
            using var dialog = new XtraFolderBrowserDialog { SelectedPath = folder.Text };
            if (dialog.ShowDialog(this) == DialogResult.OK) folder.Text = dialog.SelectedPath;
        };
        ok.Click += (_, _) =>
        {
            try
            {
                Directory.CreateDirectory(Folder);
                DialogResult = DialogResult.OK;
            }
            catch (Exception e) { XtraMessageBox.Show(this, $"This folder cannot be used.\n\n{e.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
        };
    }
}
