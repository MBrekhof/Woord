using System.Globalization;
using System.Text;
using DevExpress.XtraEditors;

namespace Woord.Ai;

/// <summary>Shows exactly what a tool of an MCP server is about to get, and asks whether that is all right.</summary>
public sealed class ApprovalForm : XtraForm
{
    public ApprovalForm(ToolCall call)
    {
        Text = "Allow this tool?";
        ClientSize = new Size(560, 360);
        MinimumSize = new Size(440, 280);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = MinimizeBox = MaximizeBox = false;

        // Tool, description and arguments come from others. Each has a place of its own, so that none can pose as another
        // or push it out of the window.
        LabelControl Line(string text, int height, bool wrap = false)
        {
            var label = new LabelControl { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, Height = height, AutoEllipsis = true, AllowHtmlString = false, UseMnemonic = false, Text = text };
            label.Appearance.TextOptions.WordWrap = wrap ? DevExpress.Utils.WordWrap.Wrap : DevExpress.Utils.WordWrap.NoWrap;
            label.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Top;
            label.Appearance.Options.UseTextOptions = true;
            return label;
        }
        Control[] lines =
        [
            Line("The assistant wants to use a tool of an MCP server.", 24),
            Line("Server: " + OneLine(call.Server), 20),
            Line("Tool: " + OneLine(call.Tool), 20),
            Line("What the server says about it: " + (string.IsNullOrWhiteSpace(call.Description) ? "nothing" : OneLine(call.Description)), 48, wrap: true),
            Line($"What it sends, {call.Arguments.Length:n0} characters:", 20)
        ];
        var arguments = new MemoEdit { Dock = DockStyle.Fill, Text = Unmasked(call.Arguments).ReplaceLineEndings() };
        arguments.Properties.ReadOnly = true;
        // No default button: this window can appear while the user is typing.
        var once = new SimpleButton { Text = "Allow once", DialogResult = DialogResult.OK };
        var session = new SimpleButton { Text = "Allow until Woord closes", DialogResult = DialogResult.Yes, Visible = call.ReadOnly };
        var deny = new SimpleButton { Text = "Do not allow", DialogResult = DialogResult.Cancel };
        CancelButton = deny;
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Margin = new Padding(0, 8, 0, 0) };
        foreach (var button in new[] { deny, session, once })
        {
            button.AutoSize = true;
            button.MinimumSize = new Size(100, 26);
            buttons.Controls.Add(button);
        }

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = lines.Length + 2, Padding = new Padding(12) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var line in lines)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, line.Height));
            line.Margin = Padding.Empty;
            layout.Controls.Add(line);
        }
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle());
        layout.Controls.Add(arguments);
        layout.Controls.Add(buttons);
        Controls.Add(layout);
        // Only now: this scales what is on the form at this moment.
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        ActiveControl = arguments;
        Shown += (_, _) => arguments.DeselectAll();
    }

    internal static string OneLine(string text) => Unmasked(string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));

    /// <summary>Writes characters that cannot be seen, or that turn the text around, as \uXXXX: they could carry text out unnoticed.</summary>
    internal static string Unmasked(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            var hidden = Rune.GetUnicodeCategory(rune) switch
            {
                UnicodeCategory.Control => rune.Value is not ('\n' or '\r' or '\t'),
                UnicodeCategory.SpaceSeparator => rune.Value != ' ',
                UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned => true,
                // variation selectors, and letters that have no shape
                _ => rune.Value is >= 0xFE00 and <= 0xFE0F or >= 0xE0100 and <= 0xE01EF or 0x034F or 0x115F or 0x1160 or 0x17B4 or 0x17B5 or 0x2800 or 0x3164 or 0xFFA0
            };
            if (hidden) foreach (var c in rune.ToString()) result.Append($"\\u{(int)c:X4}");
            else result.Append(rune.ToString());
        }
        return result.ToString();
    }

    public static Approval Ask(IWin32Window owner, ToolCall call)
    {
        using var form = new ApprovalForm(call);
        return form.ShowDialog(owner) switch { DialogResult.OK => Approval.Once, DialogResult.Yes => Approval.Session, _ => Approval.Deny };
    }
}
