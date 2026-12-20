using System.Drawing;
using System.Windows.Forms;

namespace MChub.Desktop;

/// <summary>极简输入对话框（用于修改服务器地址）。</summary>
public sealed class PromptForm : Form
{
    private readonly TextBox _input = new() { Dock = DockStyle.Top, Font = new Font("Segoe UI", 10F) };

    private PromptForm(string title, string label, string defaultValue)
    {
        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(520, 150);

        var caption = new Label
        {
            Text = label,
            Dock = DockStyle.Top,
            Height = 48,
            Padding = new Padding(12, 12, 12, 4),
            Font = new Font("Segoe UI", 9.5F),
        };
        _input.Text = defaultValue;
        _input.Margin = new Padding(12, 4, 12, 4);
        _input.Height = 30;

        var host = new Panel { Dock = DockStyle.Top, Height = 56, Padding = new Padding(12, 4, 12, 4) };
        host.Controls.Add(_input);
        _input.Dock = DockStyle.Top;

        var ok = new Button { Text = "确定", DialogResult = DialogResult.OK, Width = 90 };
        var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, Width = 90 };
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            Height = 48,
            Padding = new Padding(12, 8, 12, 8),
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);

        Controls.Add(host);
        Controls.Add(caption);
        Controls.Add(buttons);
        AcceptButton = ok;
        CancelButton = cancel;
        _input.SelectAll();
    }

    public static string? Show(IWin32Window owner, string title, string label, string defaultValue)
    {
        using var form = new PromptForm(title, label, defaultValue);
        return form.ShowDialog(owner) == DialogResult.OK ? form._input.Text.Trim() : null;
    }
}
