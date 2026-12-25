using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace MChub.App.Pages;

public sealed class PickItem
{
    public string Group = "";
    public string Value = "";
    public string Label = "";
    public bool Header;
}

/// <summary>通用选择弹窗（支持分组标题与搜索）：用于目标版本、注入器、排序等。</summary>
public sealed class PickerForm : Form
{
    private readonly List<PickItem> _all;
    private readonly PickList _list;
    private readonly UiInput _search;
    private string? _result;

    public PickerForm(string title, IReadOnlyList<PickItem> items, string current)
    {
        _all = items.ToList();
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Text = title;
        ClientSize = new Size(440, 540);
        BackColor = ThemeManager.Pal.Card;
        ForeColor = ThemeManager.Pal.Text;
        Font = Ui.F(9.5f);
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.None;

        var t = new Label
        {
            Text = title, Font = Ui.F(12f, true), ForeColor = ThemeManager.Pal.Text, BackColor = Color.Transparent,
            AutoSize = false, Location = new Point(18, 14), Size = new Size(404, 28), UseMnemonic = false,
        };
        Controls.Add(t);
        _search = new UiInput(I18n.T("store.searchPlaceholder"), 34, false, 404) { Location = new Point(18, 48) };
        _search.ValueChanged += (_, _) => ApplyFilter();
        Controls.Add(_search);
        _list = new PickList(this) { Location = new Point(10, 92), Size = new Size(420, 436) };
        Controls.Add(_list);
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var q = _search.Value.Trim();
        List<PickItem> items;
        if (q.Length == 0) items = _all;
        else
        {
            items = new List<PickItem>();
            for (int i = 0; i < _all.Count; i++)
            {
                var it = _all[i];
                if (it.Header)
                {
                    // 仅保留后面有匹配项的分组标题
                    bool any = false;
                    for (int j = i + 1; j < _all.Count && !_all[j].Header; j++)
                    {
                        if (_all[j].Label.Contains(q, StringComparison.OrdinalIgnoreCase) || _all[j].Value.Contains(q, StringComparison.OrdinalIgnoreCase)) { any = true; break; }
                    }
                    if (any) items.Add(it);
                }
                else if (it.Label.Contains(q, StringComparison.OrdinalIgnoreCase) || it.Value.Contains(q, StringComparison.OrdinalIgnoreCase)) items.Add(it);
            }
        }
        _list.SetItems(items, _result ?? "");
    }

    internal void Choose(string value)
    {
        _result = value;
        DialogResult = DialogResult.OK;
        Close();
    }

    public static string? Pick(IWin32Window owner, string title, IReadOnlyList<PickItem> items, string current)
    {
        using var f = new PickerForm(title, items, current);
        return f.ShowDialog(owner) == DialogResult.OK ? f._result : null;
    }

    private sealed class PickList : Control
    {
        private readonly PickerForm _owner;
        private readonly List<PickItem> _items = new();
        private readonly List<int> _rowY = new();
        private const int RowH = 32, HeaderH = 26;
        private int _contentH, _scroll, _hover = -1, _selected = -1;

        public PickList(PickerForm owner)
        {
            _owner = owner;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = ThemeManager.Pal.Card;
            DoubleBuffered = true;
        }

        public void SetItems(List<PickItem> items, string current)
        {
            _items.Clear();
            _items.AddRange(items);
            _rowY.Clear();
            int y = 0;
            _selected = -1;
            for (int i = 0; i < _items.Count; i++)
            {
                _rowY.Add(y);
                if (!_items[i].Header && _items[i].Value == current) _selected = i;
                y += _items[i].Header ? HeaderH : RowH;
            }
            _contentH = y;
            _hover = -1;
            _scroll = 0;
            if (_selected >= 0) _scroll = Math.Max(0, _rowY[_selected] - 40);
            Clamp();
            Invalidate();
        }

        private void Clamp() => _scroll = Math.Clamp(_scroll, 0, Math.Max(0, _contentH - Height));

        private int Hit(Point pt)
        {
            int y = pt.Y + _scroll;
            for (int i = 0; i < _items.Count; i++)
            {
                int h = _items[i].Header ? HeaderH : RowH;
                if (y >= _rowY[i] && y < _rowY[i] + h) return i;
            }
            return -1;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            _scroll -= Math.Sign(e.Delta) * 84;
            Clamp();
            Invalidate();
            base.OnMouseWheel(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var i = Hit(e.Location);
            if (i != _hover) { _hover = i; Cursor = i >= 0 && !_items[i].Header ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { _hover = -1; Cursor = Cursors.Default; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                var i = Hit(e.Location);
                if (i >= 0 && !_items[i].Header) { _owner.Choose(_items[i].Value); return; }
            }
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var p = ThemeManager.Pal;
            g.Clear(p.Card);
            using var fHead = Ui.F(8.2f, true);
            using var fItem = Ui.F(9.6f);
            for (int i = 0; i < _items.Count; i++)
            {
                int ry = _rowY[i] - _scroll;
                int h = _items[i].Header ? HeaderH : RowH;
                if (ry + h < 0 || ry > Height) continue;
                var it = _items[i];
                if (it.Header)
                {
                    Ui.Text(g, it.Label, fHead, p.Muted, new RectangleF(12, ry + 4, Width - 20, h - 4), StringAlignment.Near, StringAlignment.Center);
                }
                else
                {
                    var r = new RectangleF(2, ry + 1, Width - 4, h - 3);
                    if (i == _selected) { Ui.FillRound(g, r, ThemeManager.Alpha(p.Accent, 24), 8); Ui.StrokeRound(g, r, ThemeManager.Alpha(p.Accent, 90), 8, 1f); }
                    else if (i == _hover) Ui.FillRound(g, r, p.CardAlt, 8);
                    Ui.Text(g, it.Label, fItem, i == _selected ? p.Accent : p.Text, new RectangleF(14, ry, Width - 34, h - 2), StringAlignment.Near, StringAlignment.Center);
                    if (i == _selected)
                    {
                        using var gf = Ui.IconF(8.5f);
                        Ui.Text(g, Ui.Glyph("check"), gf, p.Accent, new RectangleF(Width - 30, ry, 22, h - 2), StringAlignment.Center, StringAlignment.Center);
                    }
                }
            }
            // 滚动条指示
            if (_contentH > Height)
            {
                var frac = (float)Height / _contentH;
                var barH = Math.Max(28, Height * frac);
                var barY = (float)(Height - barH) * (_scroll / (float)Math.Max(1, _contentH - Height));
                Ui.FillRound(g, new RectangleF(Width - 5, barY, 4, barH), ThemeManager.Alpha(p.Muted, 70), 2);
            }
        }
    }
}
