using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace MChub.App.Pages;

public interface IPageHost
{
    Bridge Bridge { get; }
    void Toast(string text, string kind = "info");
    void Navigate(string route, object? arg = null);
    void ShowLogin();
    void OpenProfile(string? username = null);
    void RefreshChrome();
    bool Confirm(string title, string text, string okText = "", bool danger = false);
    string? Prompt(string title, string label, string initial = "", bool password = false);
    Form Window { get; }
}

/// <summary>页面基类：自动滚动 + 重建式布局（语言/主题/数据变化时整体重绘）。</summary>
public abstract class PageBase : UiScroll
{
    protected readonly IPageHost Host;
    private readonly System.Windows.Forms.Timer _rebuildTimer;
    private bool _built;
    private bool _building;

    protected PageBase(IPageHost host)
    {
        Host = host;
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        _rebuildTimer = new System.Windows.Forms.Timer { Interval = 180 };
        _rebuildTimer.Tick += (_, _) => { _rebuildTimer.Stop(); if (Visible && !_building) Rebuild(); };
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (_built && Visible) { _rebuildTimer.Stop(); _rebuildTimer.Start(); }
    }

    public virtual void OnShow(object? arg) => Rebuild();
    public virtual void OnHide() { }
    protected abstract void Build();

    public void Rebuild()
    {
        if (_building) return;
        _building = true;
        try
        {
            SuspendLayout();
            AutoScrollPosition = Point.Empty;
            var old = new List<Control>();
            foreach (Control c in Controls) old.Add(c);
            Controls.Clear();
            foreach (var c in old) { try { c.Dispose(); } catch { } }
            BackColor = ThemeManager.Pal.Bg;
            _y = 0;
            Build();
            ResumeLayout(true);
            _built = true;
            Invalidate();
        }
        catch (Exception ex)
        {
            try { Host?.Toast("页面渲染异常：" + ex.Message, "error"); } catch { }
        }
        finally { _building = false; }
    }

    protected bool Building => _building;
    protected int _y;
    protected int PX => 28;
    protected int PW => Math.Max(420, ClientSize.Width - 56);
    protected static Color Accent => ThemeManager.Pal.Accent;
    protected static Color Muted => ThemeManager.Pal.Muted;
    protected static Color TextC => ThemeManager.Pal.Text;
    protected static Color CardC => ThemeManager.Pal.Card;
    protected static Color BorderC => ThemeManager.Pal.Border;
    protected static Color DangerC => ThemeManager.Pal.Danger;
    protected static Color SuccessC => ThemeManager.Pal.Success;

    // ---------- layout helpers ----------
    protected T Add<T>(T c, int x, int y, int w, int h) where T : Control
    {
        c.Location = new Point(x, y);
        c.Size = new Size(Math.Max(1, w), Math.Max(1, h));
        Controls.Add(c);
        return c;
    }

    protected Label Lbl(string text, float size = 9.5f, bool bold = false, Color? color = null, int x = 0, int y = 0, int w = 0, int h = 0, bool wrap = false)
    {
        var l = Ui.Label(text, size, bold, color ?? TextC, 0);
        l.MaximumSize = new Size(0, 0);
        l.AutoSize = false;
        l.AutoEllipsis = !wrap;
        l.UseMnemonic = false;
        Add(l, x, y, w <= 0 ? PW : w, h <= 0 ? 24 : h);
        return l;
    }

    /// <summary>标题区（eyebrow + 标题 + 说明），返回下一个可用 y。</summary>
    protected int Head(string eyebrow, string title, string sub = "", int extraBottom = 6)
    {
        var x = PX; var w = PW;
        var y = _y + 10;
        if (!string.IsNullOrEmpty(eyebrow))
        {
            var eb = Add(new Label { Text = eyebrow, Font = Ui.F(8.6f, true), ForeColor = Accent, BackColor = Color.Transparent, AutoSize = false, UseMnemonic = false }, x, y, w, 18);
            y += 20;
        }
        Add(new Label { Text = title, Font = Ui.F(19f, true), ForeColor = TextC, BackColor = Color.Transparent, AutoSize = false, UseMnemonic = false }, x, y, w, 42);
        y += 44;
        if (!string.IsNullOrEmpty(sub))
        {
            Add(new Label { Text = sub, Font = Ui.F(9.6f), ForeColor = Muted, BackColor = Color.Transparent, AutoSize = false, UseMnemonic = false }, x, y, w, 24);
            y += 26;
        }
        _y = y + extraBottom;
        return y;
    }

    protected UiCard Card(int x, int y, int w, int h)
    {
        var c = new UiCard { Fill = CardC, Line = BorderC, BackColor = CardC };
        Add(c, x, y, w, h);
        c.Resize += (_, _) => { };
        return c;
    }

    /// <summary>简单面板：在卡片内绘制文字与按钮的通用容器。</summary>
    protected UiCard TextCard(string title, string body, int x, int y, int w, int h)
    {
        var c = Card(x, y, w, h);
        c.Controls.Add(new Label { Text = title, Font = Ui.F(10.5f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(20, 14), Size = new Size(w - 40, 24), UseMnemonic = false });
        c.Controls.Add(new Label { Text = body, Font = Ui.F(9.6f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, 42), Size = new Size(w - 40, h - 50), UseMnemonic = false });
        return c;
    }

    protected UiButton Btn(string text, UiKind kind = UiKind.Secondary, int height = 36, string glyph = "", int minWidth = 0)
    {
        var b = new UiButton(text, glyph, kind, height, minWidth);
        return b;
    }

    /// <summary>设置可滚动内容的总高度。</summary>
    protected void SetContentHeight(int y) => AutoScrollMinSize = new Size(0, Math.Max(1, y));

    protected void Toast(string text, string kind = "info") => Host.Toast(text, kind);

    protected static string T(string key) => I18n.T(key);
    protected static string T(string key, params (string k, string v)[] args) => I18n.T(key, args);

    /// <summary>下载文件到本机（经桥）。</summary>
    protected async Task<System.Text.Json.JsonElement> BridgeReq(string cmd, object? payload = null, int timeoutMs = 180000)
        => await Host.Bridge.RequestAsync(cmd, payload, null, timeoutMs);

    protected static string? JStr(System.Text.Json.JsonElement e, string name)
    {
        var v = e.Get(name);
        return v is { ValueKind: System.Text.Json.JsonValueKind.String } ? v.Value.GetString() : null;
    }
}
