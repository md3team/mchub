using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace MChub.App;

public interface IWindowHost
{
    IWin32Window AsWindow { get; }
    void MinimizeWindow();
    void ToggleMaximizeWindow();
    void CloseWindow();
    void BeginWindowDrag();
}

/// <summary>应用图标（从嵌入资源 mchub.ico 读取）。</summary>
public static class AppIcon
{
    private static Image? _large;

    public static Image? Large
    {
        get
        {
            if (_large is not null) return _large;
            try
            {
                using var s = typeof(AppIcon).Assembly.GetManifestResourceStream("mchub.ico");
                if (s is null) return null;
                using var ico = new Icon(s, new Size(64, 64));
                _large = ico.ToBitmap();
            }
            catch { }
            return _large;
        }
    }

    public static Icon? WindowIcon()
    {
        try
        {
            using var s = typeof(AppIcon).Assembly.GetManifestResourceStream("mchub.ico");
            return s is null ? null : new Icon(s, 32, 32);
        }
        catch { return null; }
    }
}

/// <summary>顶栏：logo + MChub + 版本号 / 面包屑 / 窗口控制按钮。</summary>
public sealed class TopBar : Control
{
    public string Version = "v9.3.0";
    public string Crumb = "";
    public bool IsMaximized;
    private int _hoverBtn;
    private int _pressedBtn;

    public event Action? MinimizeClicked, MaximizeClicked, CloseClicked;
    public event Action? DragRequested;

    public TopBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Top;
        Height = 48;
        BackColor = ThemeManager.Pal.TitleBar;
    }

    private Rectangle BtnRect(int i) => new(Width - 46 * (3 - i), 0, 46, 44); // 0 min, 1 max, 2 close（左→右：最小化、最大化、关闭）

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var h = 0;
        for (var i = 0; i < 3; i++) if (BtnRect(i).Contains(e.Location)) h = i + 1;
        if (h != _hoverBtn) { _hoverBtn = h; Invalidate(); }
        Cursor = h > 0 ? Cursors.Hand : Cursors.Default;
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hoverBtn = 0; _pressedBtn = 0; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        if (e.Clicks >= 2 && e.Y < 44 && e.X < Width - 140) { MaximizeClicked?.Invoke(); return; }
        for (var i = 0; i < 3; i++)
        {
            if (BtnRect(i).Contains(e.Location))
            {
                _pressedBtn = i + 1;
                Invalidate();
                return;
            }
        }
        DragRequested?.Invoke();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_pressedBtn > 0)
        {
            var b = _pressedBtn;
            _pressedBtn = 0;
            Invalidate();
            if (b == 1) MinimizeClicked?.Invoke();
            else if (b == 2) MaximizeClicked?.Invoke();
            else if (b == 3) CloseClicked?.Invoke();
        }
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = ThemeManager.Pal;
        using (var bg = new SolidBrush(p.TitleBar)) g.FillRectangle(bg, ClientRectangle);
        using (var line = new Pen(ThemeManager.Alpha(p.Border, 150))) g.DrawLine(line, 0, Height - 1, Width, Height - 1);

        var img = AppIcon.Large;
        if (img is not null)
        {
            using var ia = new System.Drawing.Imaging.ImageAttributes();
            ia.SetColorKey(Color.Transparent, Color.Transparent);
            var old = g.InterpolationMode;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(img, new Rectangle(16, 10, 28, 28), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
            g.InterpolationMode = old;
        }
        else
        {
            Ui.FillRoundGrad(g, new RectangleF(16, 10, 28, 28), p.Accent, p.Accent2, 8);
        }

        var brandFont = Ui.F(13.5f, true);
        var brandW = TextRenderer.MeasureText("MChub", brandFont).Width;
        using (brandFont) Ui.Text(g, "MChub", brandFont, p.Text, new RectangleF(52, 8, brandW + 8, 30));
        // 版本 chip
        var verFont = Ui.F(8.5f, true);
        var vw = TextRenderer.MeasureText(Version, verFont).Width + 18;
        var chipX = 52 + brandW + 12;
        var vr = new RectangleF(chipX, 12, vw, 22);
        Ui.FillRound(g, vr, p.AccentSoft, 11);
        using (verFont) Ui.Text(g, Version, verFont, p.Accent, vr, StringAlignment.Center, StringAlignment.Center);

        if (!string.IsNullOrEmpty(Crumb))
        {
            using var f = Ui.F(9.5f);
            Ui.Text(g, "MChub  ›  " + Crumb, f, p.Muted, new RectangleF(chipX + vw + 20, 8, 420, 30));
        }

        for (var i = 0; i < 3; i++)
        {
            var r = BtnRect(i);
            var hov = _hoverBtn == i + 1;
            var prs = _pressedBtn == i + 1;
            if (hov || prs)
            {
                using var b = new SolidBrush(i == 2 ? ColorTranslator.FromHtml("#e81123") : ThemeManager.Alpha(p.Border, 140));
                g.FillRectangle(b, r);
            }
            var fg = i == 2 && hov ? Color.White : p.Text;
            using var gf = Ui.IconF(9.5f);
            using var gb = new SolidBrush(fg);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            var glyph = i == 0 ? "\uE921" : i == 1 ? (IsMaximized ? "\uE923" : "\uE922") : "\uE8BB";
            g.DrawString(glyph, gf, gb, r, sf);
        }
    }
}

/// <summary>左侧主导航（仿草图：启动 / 下载▾ / 联机房间 / 游戏频道▾ / 底部账号 + 设置）。</summary>
public sealed class NavSidebar : Control
{
    private sealed class Row
    {
        public string Key = "";
        public string Glyph = "";
        public string Text = "";
        public int Indent;
        public bool IsGroup;
        public bool Active;
        public Rectangle Rect;
    }

    private readonly List<Row> _rows = new();
    private readonly HashSet<string> _collapsed = new();
    private string _route = "start";
    private Row? _hover;
    private string? _pressKey;

    public event Action<string>? NavigateRequested;
    public event Action? AccountRequested;
    public event Action? SettingsRequested;

    public NavSidebar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Width = 224;
        Dock = DockStyle.Left;
        BackColor = ThemeManager.Pal.Card;
        Cursor = Cursors.Default;
    }

    public void SetRoute(string route)
    {
        _route = route ?? "";
        Invalidate();
    }

    private static readonly (string Key, string Glyph, string Children)[] Groups =
    {
        ("download", "download", "download/vanilla|download/versions|download/shaders|download/modpacks|download/mods"),
        ("channel", "chat", "channel/mail|channel/forum|channel/social|channel/news"),
    };

    private void LayoutRows(Graphics? g = null)
    {
        _rows.Clear();
        if (g is null) return;
        const int pad = 10;
        var w = Width - pad * 2;
        var y = 8;
        Row Add(string key, string glyph, string text, int indent, bool group)
        {
            var h = group || indent == 0 ? 38 : 34;
            var r = new Row { Key = key, Glyph = glyph, Text = text, Indent = indent, IsGroup = group, Rect = new Rectangle(pad + (indent > 0 ? 12 : 0), y, w - (indent > 0 ? 12 : 0), h) };
            _rows.Add(r);
            y += h + (indent == 0 ? 2 : 2);
            return r;
        }

        Add("start", "play", I18n.T("nav.start"), 0, false);
        y += 6;
        Add("download", "download", I18n.T("nav.downloads"), 0, true);
        if (!_collapsed.Contains("download"))
        {
            Add("download/vanilla", "cube", I18n.T("nav.vanilla"), 1, false);
            Add("download/versions", "layers", I18n.T("nav.versions"), 1, false);
            Add("download/shaders", "sparkle", I18n.T("nav.shaders"), 1, false);
            Add("download/modpacks", "package", I18n.T("nav.modpacks"), 1, false);
            Add("download/mods", "puzzle", I18n.T("nav.mods"), 1, false);
        }
        y += 6;
        Add("rooms", "server", I18n.T("nav.rooms"), 0, false);
        Add("hub", "people", I18n.T("nav.hub"), 0, false);
        y += 6;
        Add("channel", "chat", I18n.T("nav.channel"), 0, true);
        if (!_collapsed.Contains("channel"))
        {
            Add("channel/mail", "mail", I18n.T("nav.mail"), 1, false);
            Add("channel/forum", "edit", I18n.T("nav.forum"), 1, false);
            Add("channel/social", "people", "社交", 1, false);
            Add("channel/news", "globe", "MC 新闻", 1, false);
        }

        // 底部：账号 / 设置
        var by = Height - 10 - 40 - 40;
        var activeGroup = "download";
        var activeChild = _route.StartsWith("download/", StringComparison.Ordinal) ? _route : null;
        var activeChannel = _route.StartsWith("channel/", StringComparison.Ordinal) ? _route : null;

        foreach (var r in _rows)
        {
            if (r.IsGroup)
            {
                r.Active = (r.Key == "download" && activeChild is not null) || (r.Key == "channel" && activeChannel is not null);
            }
            else
            {
                r.Active = r.Key == _route;
            }
        }

        // bottom rows
        _rows.RemoveAll(r => r.Key is "_account" or "settings");

        var acc = new Row { Key = "_account", Glyph = App.User is null ? "login" : "user", Text = App.User is null ? I18n.T("nav.login") : App.User.Display + "  #" + App.User.Uid, Rect = new Rectangle(pad, by, w, 40), Active = _route == "profile" };
        var set = new Row { Key = "settings", Glyph = "settings", Text = I18n.T("nav.settings"), Rect = new Rectangle(pad, by + 44, w, 40), Active = _route == "settings" };
        _rows.Add(acc);
        _rows.Add(set);
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        Row? hit = null;
        foreach (var r in _rows) if (r.Rect.Contains(e.Location)) { hit = r; break; }
        if (!ReferenceEquals(hit, _hover)) { _hover = hit; Invalidate(); }
        Cursor = hit is null || (hit.IsGroup && false) ? Cursors.Default : Cursors.Hand;
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hover = null; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        Row? hit = null;
        foreach (var r in _rows) if (r.Rect.Contains(e.Location)) { hit = r; break; }
        if (hit is null) return;
        _pressKey = hit.Key;
        if (hit.IsGroup)
        {
            if (_collapsed.Contains(hit.Key)) _collapsed.Remove(hit.Key); else _collapsed.Add(hit.Key);
            Invalidate();
            return;
        }
        if (hit.Key == "_account") AccountRequested?.Invoke();
        else if (hit.Key == "settings") SettingsRequested?.Invoke();
        else NavigateRequested?.Invoke(hit.Key);
    }

    protected override void OnMouseUp(MouseEventArgs e) { _pressKey = null; Invalidate(); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = ThemeManager.Pal;
        using (var bg = new SolidBrush(p.Card)) g.FillRectangle(bg, ClientRectangle);
        using (var line = new Pen(p.Border)) g.DrawLine(line, Width - 1, 0, Width - 1, Height);
        LayoutRows(g);

        foreach (var r in _rows)
        {
            var rect = r.Rect;
            var hov = ReferenceEquals(_hover, r);
            var rounded = new RectangleF(rect.X, rect.Y, rect.Width, rect.Height);
            if (r.Active)
            {
                using var b = new SolidBrush(r.Key == "_account" || r.Key == "settings" ? p.AccentSoft : p.AccentSoft);
                g.FillPath(b, Ui.Round(rounded, 11));
            }
            else if (hov)
            {
                using var b = new SolidBrush(p.CardAlt);
                g.FillPath(b, Ui.Round(rounded, 11));
            }

            var fg = r.Active ? (r.Key is "_account" or "settings" or "start" || !r.IsGroup ? p.Accent : p.Accent) : p.Text;
            if (r.IsGroup) fg = r.Active ? p.Accent : p.Muted;
            var gx = rect.X + (r.Indent > 0 ? 12 : 16);
            using (var gf = Ui.IconF(r.Indent > 0 ? 10.5f : 12f))
            using (var gb = new SolidBrush(r.IsGroup ? (r.Active ? p.Accent : p.Muted) : (r.Active ? p.Accent : p.Muted)))
            {
                using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(Ui.Glyph(r.Glyph), gf, gb, new RectangleF(gx, rect.Y, 22, rect.Height), sf);
            }
            var tx = gx + 28;
            using (var f = Ui.F(r.Indent > 0 ? 9.6f : 10f, r.Active && !r.IsGroup))
            {
                Ui.Text(g, r.Text, f, r.Active && !r.IsGroup ? p.Accent : (r.IsGroup ? p.Text : p.Text), new RectangleF(tx, rect.Y, rect.Width - (tx - rect.X) - 22, rect.Height));
            }
            if (r.IsGroup)
            {
                using var gf = Ui.IconF(8f);
                using var gb = new SolidBrush(p.Faint);
                using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(_collapsed.Contains(r.Key) ? Ui.Glyph("chevronRight") : Ui.Glyph("chevronDown"), gf, gb, new RectangleF(rect.Right - 26, rect.Y, 20, rect.Height), sf);
            }
            if (r.IsGroup && r.Active)
            {
                using var b = new SolidBrush(p.Accent);
                g.FillEllipse(b, rect.Right - 16, rect.Y + rect.Height / 2f - 3, 6, 6);
            }
            if (r.Key == "_account" && App.User is not null)
            {
                // 用头像替换 glyph
                var ar = new RectangleF(gx - 2, rect.Y + (rect.Height - 24) / 2f, 24, 24);
                AvatarPainter.DrawPlatform(g, ar, App.User, 7);
            }
        }
    }
}

/// <summary>底部居中的轻提示。</summary>
public sealed class ToastPanel : Control
{
    private string _text = "";
    private Color _fg = Color.White;
    private Color _bg = ColorTranslator.FromHtml("#1f2a44");
    private bool _error;

    public ToastPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        Visible = false;
        BackColor = Color.Transparent;
        Cursor = Cursors.Default;
    }

    public void SetToast(string text, bool error)
    {
        _text = text ?? "";
        _error = error;
        using var f = Ui.F(9.5f, true);
        var w = Math.Min(760, TextRenderer.MeasureText(_text, f).Width + 56);
        Width = w;
        Height = 42;
        if (Parent is not null) Location = new Point((Parent.ClientSize.Width - Width) / 2, Parent.ClientSize.Height - 76);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = ThemeManager.Pal;
        var bg = _error ? ColorTranslator.FromHtml("#c81e3a") : ColorTranslator.FromHtml("#1b2740");
        var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
        Ui.FillRound(g, new RectangleF(2, 4, Width - 4, Height - 4), ThemeManager.Alpha(Color.Black, 30), 12);
        Ui.FillRound(g, r, bg, 12);
        using var f = Ui.F(9.5f, true);
        Ui.Text(g, _text, f, Color.White, new RectangleF(14, 0, Width - 28, Height), StringAlignment.Center, StringAlignment.Center);
    }
}

/// <summary>确认弹窗（原生 WinForms）。</summary>
public sealed class ConfirmDialog : Form
{
    public static bool Ask(IWin32Window? owner, string title, string text, string okText = "", string cancelText = "", bool danger = false)
    {
        using var dlg = new ConfirmDialog(title, text, okText, cancelText, danger);
        var r = owner is null ? dlg.ShowDialog() : dlg.ShowDialog(owner);
        return r == DialogResult.OK;
    }

    public ConfirmDialog(string title, string text, string okText, string cancelText, bool danger)
    {
        var p = ThemeManager.Pal;
        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = p.Card;
        Font = Ui.F(10f);
        ClientSize = new Size(440, 190);
        DoubleBuffered = true;

        var lbl = new Label { Text = text, ForeColor = p.Text, Font = Ui.F(10f), AutoSize = false, Location = new Point(24, 22), Size = new Size(392, 100), UseMnemonic = false };
        Controls.Add(lbl);
        var ok = new UiButton(okText.Length > 0 ? okText : I18n.T("common.confirm"), "", danger ? UiKind.Danger : UiKind.Primary, 36, 96) { Location = new Point(440 - 24 - 96 - 8 - 96, 140), Size = new Size(96, 36) };
        var cancel = new UiButton(cancelText.Length > 0 ? cancelText : I18n.T("common.cancel"), "", UiKind.Secondary, 36, 96) { Location = new Point(440 - 24 - 96, 140), Size = new Size(96, 36) };
        // UiButton 自绘文字居中，不受 Size 影响
        ok.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        Controls.Add(ok);
        Controls.Add(cancel);
        AcceptButton = null;
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
    }
}

/// <summary>单行输入弹窗。</summary>
public sealed class InputDialog : Form
{
    public static string? Ask(IWin32Window? owner, string title, string label, string initial = "", bool password = false)
    {
        using var dlg = new InputDialog(title, label, initial, password);
        var r = owner is null ? dlg.ShowDialog() : dlg.ShowDialog(owner);
        return r == DialogResult.OK ? dlg.Value : null;
    }

    public string Value => _input.Value.Trim();
    private readonly UiInput _input;

    public InputDialog(string title, string label, string initial, bool password)
    {
        var p = ThemeManager.Pal;
        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = p.Card;
        Font = Ui.F(10f);
        ClientSize = new Size(440, 170);
        var lbl = new Label { Text = label, ForeColor = p.Muted, Font = Ui.F(9.5f), AutoSize = false, Location = new Point(24, 18), Size = new Size(392, 22), UseMnemonic = false };
        _input = new UiInput("", 38, password, 392) { Location = new Point(24, 46), Size = new Size(392, 38), Value = initial };
        Controls.Add(lbl);
        Controls.Add(_input);
        var ok = new UiButton(I18n.T("common.save"), "", UiKind.Primary, 36, 96) { Location = new Point(440 - 24 - 96 - 8 - 96, 112), Size = new Size(96, 36) };
        var cancel = new UiButton(I18n.T("common.cancel"), "", UiKind.Secondary, 36, 96) { Location = new Point(440 - 24 - 96, 112), Size = new Size(96, 36) };
        ok.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        _input.Submitted += (_, _) => { DialogResult = DialogResult.OK; Close(); };
        Controls.Add(ok);
        Controls.Add(cancel);
        Shown += (_, _) => { _input.Box.Focus(); _input.Box.SelectAll(); };
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
    }
}
