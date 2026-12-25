using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace MChub.App;

public enum UiKind { Primary, Secondary, Ghost, Danger, Soft }

/// <summary>原生 UI 基础绘制与控件。</summary>
public static class Ui
{
    public const string FontName = "Microsoft YaHei UI";
    public const string IconFont = "Segoe MDL2 Assets";

    public static readonly Dictionary<string, string> Icons = new()
    {
        ["play"] = "\uE768", ["pause"] = "\uE769", ["stop"] = "\uE71A", ["add"] = "\uE710", ["close"] = "\uE711",
        ["delete"] = "\uE74D", ["settings"] = "\uE713", ["search"] = "\uE721", ["refresh"] = "\uE72C",
        ["down"] = "\uE70D", ["up"] = "\uE70E", ["left"] = "\uE76B", ["right"] = "\uE76C",
        ["star"] = "\uE734", ["starFill"] = "\uE735", ["people"] = "\uE716", ["mail"] = "\uE715",
        ["chat"] = "\uE8BD", ["download"] = "\uE896", ["upload"] = "\uE898", ["lock"] = "\uE72E",
        ["warning"] = "\uE7BA", ["check"] = "\uE73E", ["edit"] = "\uE70F", ["folder"] = "\uE8B7",
        ["copy"] = "\uE8C8", ["globe"] = "\uE774", ["home"] = "\uE80F", ["list"] = "\uE8FD",
        ["info"] = "\uE946", ["clock"] = "\uE823", ["calendar"] = "\uE787", ["pin"] = "\uE718",
        ["more"] = "\uE712", ["save"] = "\uE74E", ["user"] = "\uE77B", ["zoom"] = "\uE71E",
        ["shirt"] = "\uE790", ["image"] = "\uE91B", ["flag"] = "\uE7C1", ["undo"] = "\uE7A7",
        ["cube"] = "\uE80F", ["layers"] = "\uE8FD", ["sparkle"] = "\uE734", ["package"] = "\uE8B7",
        ["puzzle"] = "\uE7C1", ["server"] = "\uE716", ["heart"] = "\uEB51",
    };

    public static string Glyph(string name) => Icons.TryGetValue(name, out var g) ? g : "\uE946";

    /// <summary>词典快捷方式（与 PageBase.T 等价，便于 using static Ui 的文件直接调用）。</summary>
    public static string T(string key) => I18n.T(key);
    public static string T(string key, params (string k, string v)[] args) => I18n.T(key, args);

    public static Color C(string hex) => ColorTranslator.FromHtml(hex);

    public static Font F(float size, bool bold = false) => new(FontName, size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);
    public static Font IconF(float size) => new(IconFont, size, FontStyle.Regular, GraphicsUnit.Point);

    public static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        var d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
        if (d <= 0.5f) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void FillRound(Graphics g, RectangleF r, Color c, float rad)
    {
        using var path = Round(r, rad);
        using var br = new SolidBrush(c);
        g.FillPath(br, path);
    }

    public static void FillRoundGrad(Graphics g, RectangleF r, Color a, Color b, float rad, float angle = 0)
    {
        using var path = Round(r, rad);
        using var br = new LinearGradientBrush(r, a, b, angle);
        g.FillPath(br, path);
    }

    public static void StrokeRound(Graphics g, RectangleF r, Color c, float rad, float w = 1f)
    {
        using var path = Round(r, rad);
        using var pen = new Pen(c, w);
        g.DrawPath(pen, path);
    }

    public static void Text(Graphics g, string text, Font f, Color c, RectangleF r, StringAlignment h = StringAlignment.Near, StringAlignment v = StringAlignment.Center, bool wrap = false, bool ellipsis = true)
    {
        using var br = new SolidBrush(c);
        using var sf = new StringFormat { Alignment = h, LineAlignment = v, Trimming = ellipsis ? StringTrimming.EllipsisCharacter : StringTrimming.None, FormatFlags = wrap ? 0 : StringFormatFlags.NoWrap };
        g.DrawString(text ?? "", f, br, r, sf);
    }

    public static void Text(Graphics g, string text, Font f, Color c, float x, float y, float w, float h, StringAlignment hAlign = StringAlignment.Near, StringAlignment vAlign = StringAlignment.Center, bool wrap = false)
        => Text(g, text, f, c, new RectangleF(x, y, w, h), hAlign, vAlign, wrap);

    public static Label Label(string text, float size = 9.5f, bool bold = false, Color? color = null, int maxWidth = 0)
    {
        var l = new Label
        {
            Text = text ?? "",
            Font = F(size, bold),
            ForeColor = color ?? ThemeManager.Pal.Text,
            BackColor = Color.Transparent,
            AutoSize = true,
            UseMnemonic = false,
            Margin = new Padding(0),
        };
        if (maxWidth > 0) { l.AutoSize = false; l.AutoEllipsis = true; l.Width = maxWidth; }
        return l;
    }

    public static Label MutedLabel(string text, float size = 9f) => Label(text, size, false, ThemeManager.Pal.Muted);

    /// <summary>小圆角标签（用于类型/已安装等徽标）。</summary>
    public static Label Chip(string text, Color? fg = null, Color? bg = null, float size = 8f)
    {
        var l = new Label
        {
            Text = " " + text + " ",
            Font = F(size, true),
            ForeColor = fg ?? ThemeManager.Pal.Accent,
            BackColor = bg ?? ThemeManager.Pal.AccentSoft,
            AutoSize = true,
            Padding = new Padding(5, 2, 5, 2),
            Margin = new Padding(0),
            UseMnemonic = false,
        };
        return l;
    }

    public static UiScroll Scroll()
    {
        return new UiScroll { Dock = DockStyle.Fill, AutoScroll = true };
    }

    public static FlowLayoutPanel Row(int gap = 8)
    {
        return new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Color.Transparent, Margin = new Padding(0), Padding = new Padding(0) };
    }

    public static FlowLayoutPanel Wrap(int gap = 8)
    {
        return new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, WrapContents = true, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Color.Transparent, Margin = new Padding(0), Padding = new Padding(0) };
    }

    public static void SafeUi(Action a)
    {
        try { a(); } catch { /* 页面刷新期间忽略 */ }
    }
}

public class UiButton : Control
{
    public UiKind Kind;
    private string _glyph = "";
    /// <summary>图标：可直接传 Icons 名称（如 "folder"）或已映射的单个字形字符。</summary>
    public string Glyph
    {
        get => _glyph;
        set => _glyph = string.IsNullOrEmpty(value) ? "" : (value.Length == 1 ? value : Ui.Glyph(value));
    }
    public int GlyphSize = 12;
    public bool Busy;
    private bool _hover, _down;

    public UiButton(string text, string glyph = "", UiKind kind = UiKind.Secondary, int height = 36, int minWidth = 0)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        Text = text ?? "";
        Glyph = glyph ?? "";
        Kind = kind;
        Font = Ui.F(9.5f, false);
        Height = height;
        Cursor = Cursors.Hand;
        BackColor = Color.Transparent;
        Margin = new Padding(0);
        Measure();
        if (minWidth > 0 && Width < minWidth) Width = minWidth;
    }

    public void Measure()
    {
        var f = Font ?? Ui.F(9.5f);
        var w = TextRenderer.MeasureText(Text, f).Width;
        var gw = string.IsNullOrEmpty(Glyph) ? 0 : (int)(Height * 0.46);
        var pad = Height >= 40 ? 22 : 14;
        Width = Math.Max(Width, pad * 2 + gw + (gw > 0 && w > 0 ? 8 : 0) + w);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _down = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var p = ThemeManager.Pal;
        var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
        var rad = Math.Min(10f, Height / 2f);
        Color fg = p.Text;
        if (!Enabled)
        {
            Ui.FillRound(g, r, p.CardAlt, rad);
            Ui.StrokeRound(g, r, p.Border, rad);
            fg = p.Faint;
        }
        else switch (Kind)
        {
            case UiKind.Primary:
                if (_down) Ui.FillRoundGrad(g, r, ThemeManager.Mix(p.Accent, Color.Black, 0.12f), p.Accent, rad);
                else Ui.FillRoundGrad(g, r, p.Accent, _hover ? ThemeManager.Mix(p.Accent, p.Accent2, 0.6f) : p.Accent2, rad);
                fg = Color.White;
                break;
            case UiKind.Soft:
                Ui.FillRound(g, r, _hover ? ThemeManager.Mix(p.AccentSoft, p.Accent, 0.12f) : p.AccentSoft, rad);
                fg = p.Accent;
                break;
            case UiKind.Danger:
                Ui.FillRound(g, r, _hover ? ColorTranslator.FromHtml("#fff0f3") : Color.White, rad);
                Ui.StrokeRound(g, r, ColorTranslator.FromHtml("#fecdd6"), rad);
                fg = p.Danger;
                break;
            case UiKind.Ghost:
                if (_hover) Ui.FillRound(g, r, p.CardAlt, rad);
                fg = p.Muted;
                break;
            default:
                Ui.FillRound(g, r, _hover ? p.CardAlt : p.Card, rad);
                Ui.StrokeRound(g, r, p.Border, rad);
                fg = p.Text;
                break;
        }

        var hasGlyph = !string.IsNullOrEmpty(Glyph);
        var hasText = !string.IsNullOrEmpty(Text);
        int gw = hasGlyph ? (int)(Height * 0.46) : 0;
        var tw = hasText ? TextRenderer.MeasureText(Text, Font).Width : 0;
        var total = gw + (gw > 0 && hasText ? 8 : 0) + tw;
        var x = (Width - total) / 2f;
        if (hasGlyph)
        {
            using var gf = Ui.IconF(Math.Max(8.5f, Height * 0.30f));
            using var gb = new SolidBrush((Kind == UiKind.Danger && Enabled) ? p.Danger : fg);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(Glyph, gf, gb, new RectangleF(x, 1, gw + 2, Height - 2), sf);
            x += gw + 8;
        }
        if (hasText)
            Ui.Text(g, Text, Font, (Kind == UiKind.Danger && Enabled) ? p.Danger : fg, new RectangleF(x, 1, tw + 6, Height - 2));
    }
}

public sealed class UiIconBtn : Control
{
    public string Glyph;
    public Color? Tint;
    public bool Danger;
    private bool _hover;
    private int _size = 26;

    public UiIconBtn(string glyph, int size = 26, string tip = "")
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        Glyph = Ui.Glyph(glyph);
        Size = new Size(size, size);
        _size = size;
        Cursor = Cursors.Hand;
        BackColor = Color.Transparent;
        Margin = new Padding(0);
        if (tip.Length > 0) { var tt = new ToolTip(); tt.SetToolTip(this, tip); }
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var p = ThemeManager.Pal;
        if (_hover) Ui.FillRound(g, new RectangleF(0, 0, Width, Height), Danger ? ColorTranslator.FromHtml("#ffe9ee") : p.CardAlt, 8);
        Color c = Tint ?? (Danger ? p.Danger : (_hover ? p.Text : p.Muted));
        using var f = Ui.IconF(_size * 0.42f);
        using var br = new SolidBrush(c);
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(Glyph, f, br, new RectangleF(0, 0, Width, Height), sf);
    }
}

public sealed class UiToggle : Control
{
    private bool _checked;
    public bool Checked { get => _checked; set { if (_checked != value) { _checked = value; Invalidate(); } } }
    public event EventHandler? CheckedChanged;
    private bool _hover;

    public UiToggle(bool initial = false)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        Size = new Size(42, 24);
        Cursor = Cursors.Hand;
        BackColor = Color.Transparent;
        _checked = initial;
        Margin = new Padding(0);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnClick(EventArgs e)
    {
        _checked = !_checked;
        Invalidate();
        CheckedChanged?.Invoke(this, EventArgs.Empty);
        base.OnClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var p = ThemeManager.Pal;
        var r = new RectangleF(0, 0, Width - 1, Height - 1);
        if (_checked) Ui.FillRoundGrad(g, r, p.Accent, p.Accent2, Height / 2f);
        else Ui.FillRound(g, r, _hover ? ThemeManager.Mix(p.Border, p.Faint, 0.4f) : ColorTranslator.FromHtml("#d5dcea"), Height / 2f);
        var d = Height - 6;
        var x = _checked ? Width - d - 3 : 3;
        using var br = new SolidBrush(Color.White);
        g.FillEllipse(br, x, 3, d, d);
    }
}

public sealed class UiInput : Panel
{
    public readonly TextBox Box;
    private bool _focus;
    private string _placeholder = "";
    public event EventHandler? Submitted;

    public UiInput(string placeholder = "", int height = 38, bool password = false, int width = 240, bool multiline = false)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = ThemeManager.Pal.Card;
        Height = height;
        Width = width;
        Padding = new Padding(12, 8, 12, 8);
        Margin = new Padding(0);
        Box = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = ThemeManager.Pal.Card,
            ForeColor = ThemeManager.Pal.Text,
            Font = Ui.F(10f),
            Dock = DockStyle.Fill,
            PlaceholderText = placeholder ?? "",
            UseSystemPasswordChar = password,
            Multiline = multiline,
            ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None,
        };
        if (multiline) { Padding = new Padding(12, 10, 12, 10); }
        Controls.Add(Box);
        _placeholder = placeholder ?? "";
        Box.Enter += (_, _) => { _focus = true; Invalidate(); };
        Box.Leave += (_, _) => { _focus = false; Invalidate(); };
        Box.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && !multiline)
            {
                e.SuppressKeyPress = true;
                Submitted?.Invoke(this, EventArgs.Empty);
            }
        };
        Box.TextChanged += (_, _) => ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? ValueChanged;
    public string Value { get => Box.Text; set => Box.Text = value ?? ""; }
    public bool ReadOnly { get => Box.ReadOnly; set { Box.ReadOnly = value; Box.BackColor = value ? ThemeManager.Pal.CardAlt : ThemeManager.Pal.Card; Invalidate(); } }

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        if (Region is not null) { Region.Dispose(); }
        Region = new Region(Ui.Round(ClientRectangle, 9));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var p = ThemeManager.Pal;
        var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
        Ui.FillRound(g, r, ReadOnly ? p.CardAlt : p.Card, 9);
        Ui.StrokeRound(g, r, _focus ? p.Accent : p.Border, 9, _focus ? 1.6f : 1f);
    }
}

public sealed class UiCard : Panel
{
    public int Radius = 14;
    public Color Fill;
    public Color Line;
    public bool Shadow;

    public UiCard()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = ThemeManager.Pal.Card;
        Fill = ThemeManager.Pal.Card;
        Line = ThemeManager.Pal.Border;
        Margin = new Padding(0);
    }

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        if (Width > 0 && Height > 0)
        {
            try { Region?.Dispose(); Region = new Region(Ui.Round(new RectangleF(0, 0, Width, Height), Radius)); } catch { }
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
        Ui.FillRound(g, r, Fill, Radius);
        if (Line.A > 0) Ui.StrokeRound(g, r, Line, Radius);
        base.OnPaint(e); // 允许外部通过 Paint 事件在卡片背景之上绘制自定义内容
    }
}

public class UiScroll : Panel
{
    public UiScroll()
    {
        AutoScroll = true;
        BackColor = ThemeManager.Pal.Bg;
        Dock = DockStyle.Fill;
    }

    public void ScrollToTop() => AutoScrollPosition = new Point(0, 0);
}

/// <summary>虚线边框的画布容器（小组件画布使用）。</summary>
public sealed class DashPanel : Panel
{
    public Color DashColor = ColorTranslator.FromHtml("#b9c7e2");
    public float Radius = 16;

    public DashPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = ThemeManager.Pal.Card;
        Margin = new Padding(0);
    }

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        if (Width > 0 && Height > 0)
        {
            try { Region?.Dispose(); Region = new Region(Ui.Round(new RectangleF(0, 0, Width, Height), Radius)); } catch { }
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(1f, 1f, Width - 2, Height - 2);
        using var path = Ui.Round(r, Radius);
        using var br = new SolidBrush(BackColor);
        g.FillPath(br, path);
        using var pen = new Pen(DashColor, 1.3f) { DashPattern = new[] { 6f, 5f } };
        g.DrawPath(pen, path);
    }
}
