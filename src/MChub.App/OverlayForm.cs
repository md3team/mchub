using System.Drawing.Drawing2D;
using System.Text.Json;

namespace MChub.App;

/// <summary>
/// 游戏内叠加页 v2（原生全屏置顶层，仿 osu! 现代 UI）。
/// Shift+Tab 呼出/关闭（全局热键由 MainForm 注册）；Esc 关闭。
/// 显示：时间/日期、账号（昵称 #UID · 等级 · 经验）、今日成长来源与成就进度、未读通知/邮件/群消息。
/// </summary>
public sealed class OverlayForm : Form
{
    private readonly MainForm _main;
    private readonly System.Windows.Forms.Timer _tick = new() { Interval = 1000 };
    private readonly System.Windows.Forms.Timer _refresh = new() { Interval = 15000 };
    private Rectangle _rClose, _rOpen;
    private int _notifUnread, _mailUnread, _groupUnread;
    private bool _busy;
    private bool _allowClose;

    public OverlayForm(MainForm main)
    {
        _main = main;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Color.FromArgb(12, 16, 28);
        Opacity = 0.94;
        DoubleBuffered = true;
        KeyPreview = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        _tick.Tick += (_, _) => Invalidate();
        _refresh.Tick += async (_, _) => await RefreshDataAsync();
    }

    public bool Open => Visible;

    public void Toggle()
    {
        if (Visible) { CloseOverlay(); return; }
        try { Bounds = (Screen.PrimaryScreen ?? Screen.AllScreens[0]).Bounds; } catch { }
        Show();
        BringToFront();
        Activate();
        _tick.Start();
        _refresh.Start();
        _ = RefreshDataAsync();
        _ = App.ReportGrowthEventAsync("overlay");
    }

    public void CloseOverlay()
    {
        _tick.Stop();
        _refresh.Stop();
        Hide();
    }

    /// <summary>由主窗关闭时调用：真正销毁叠加页。</summary>
    public void ForceClose()
    {
        _allowClose = true;
        try { _tick.Stop(); _refresh.Stop(); _tick.Dispose(); _refresh.Dispose(); } catch { }
        Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_allowClose && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; CloseOverlay(); return; }
        base.OnFormClosing(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { CloseOverlay(); e.Handled = true; e.SuppressKeyPress = true; }
        base.OnKeyDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            if (_rClose.Contains(e.Location)) { CloseOverlay(); return; }
            if (_rOpen.Contains(e.Location)) { CloseOverlay(); _main.ShowFromOverlay(); return; }
        }
        base.OnMouseUp(e);
    }

    private async Task RefreshDataAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            _ = App.FetchGrowthAsync();
            try { var n = await App.Api.SendAsync(HttpMethod.Get, "api/notifications", null, auth: true, timeoutMs: 6000, retry: false); _notifUnread = n.Int("unread"); } catch { }
            try { var m = await App.Api.SendAsync(HttpMethod.Get, "api/mail/unread", null, auth: true, timeoutMs: 6000, retry: false); _mailUnread = m.Int("unread"); } catch { }
            try { var g = await App.Api.SendAsync(HttpMethod.Get, "api/groups", null, auth: true, timeoutMs: 6000, retry: false); _groupUnread = g.Arr("items").Sum(x => x.Int("unread")); } catch { }
        }
        finally { _busy = false; }
        if (Visible) Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        var W = ClientSize.Width;
        var H = ClientSize.Height;

        // 背景：深色渐变
        using (var lg = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(1, W), Math.Max(1, H)), Color.FromArgb(20, 26, 46), Color.FromArgb(8, 10, 18), 60f))
            g.FillRectangle(lg, 0, 0, W, H);
        using (var glow = new SolidBrush(Color.FromArgb(28, 80, 130, 255))) g.FillEllipse(glow, W - 520, -260, 720, 720);
        using (var glow2 = new SolidBrush(Color.FromArgb(20, 40, 200, 170))) g.FillEllipse(glow2, -260, H - 460, 620, 620);

        var cw = Math.Min(980, W - 120);
        var cx = (W - cw) / 2;
        var top = Math.Max(40, (H - 660) / 2);
        var card = new RectangleF(cx, top, cw, 660);
        using (var path = Round(card, 22))
        {
            using (var bg = new SolidBrush(Color.FromArgb(232, 16, 20, 34))) g.FillPath(bg, path);
            using (var border = new Pen(Color.FromArgb(80, 110, 140, 255), 1.4f)) g.DrawPath(border, path);
        }

        var accent = Color.FromArgb(104, 142, 255);
        var txt = Color.FromArgb(240, 244, 255);
        var muted = Color.FromArgb(160, 172, 200);
        var faint = Color.FromArgb(110, 122, 152);
        float x = cx + 44, y = top + 30;

        Ui.Text(g, "MCHUB · 游戏内叠加页 v2", Ui.F(11f, true), accent, new RectangleF(x, y, 420, 24));
        Ui.Text(g, "Shift + Tab 或 Esc 关闭", Ui.F(9f), muted, new RectangleF(cx + cw - 330, y + 2, 286, 22), StringAlignment.Far);
        y += 40;

        // 时钟 + 日期
        var now = DateTime.Now;
        Ui.Text(g, now.ToString("HH:mm:ss"), Ui.F(52f, true), txt, new RectangleF(x, y, 420, 72));
        var week = "星期" + "日一二三四五六"[(int)now.DayOfWeek];
        Ui.Text(g, now.ToString("yyyy年M月d日") + "  " + week, Ui.F(13f), muted, new RectangleF(x + 440, y + 22, 420, 28));
        // 在线状态
        var onTxt = App.GameRunning ? "● 游戏运行中" : "● 空闲在线";
        Ui.Text(g, onTxt, Ui.F(10f), Color.FromArgb(130, 230, 190), new RectangleF(x + 440, y + 54, 420, 20));
        Ui.Text(g, UserLine(), Ui.F(10.5f), txt, new RectangleF(x + 440, y + 76, 420, 24));
        y += 92;

        using (var line = new Pen(Color.FromArgb(40, 255, 255, 255), 1f)) g.DrawLine(line, x, y, cx + cw - 44, y);
        y += 22;

        // 左列：今日成长
        var lw = (cw - 88 - 30) / 2;
        Ui.Text(g, "今日成长", Ui.F(11.5f, true), txt, new RectangleF(x, y, lw, 24));
        y += 34;
        var gr = App.Growth;
        if (gr is { ValueKind: JsonValueKind.Object } gv)
        {
            var level = gv.Int("level", 1);
            var exp = gv.Int("experience", 0);
            var inLevel = gv.Int("inLevel", 0);
            var need = Math.Max(1, gv.Int("need", 60));
            var unlocked = gv.Int("unlockedCount", 0);
            var total = gv.Int("totalCount", 12);
            Ui.Text(g, "Lv." + level + "   经验 " + exp + " EXP", Ui.F(13f, true), txt, new RectangleF(x, y, lw, 26));
            // 经验进度条
            var barR = new RectangleF(x, y + 34, lw - 10, 10);
            Ui.FillRound(g, barR, Color.FromArgb(60, 255, 255, 255), 5);
            var frac = Math.Clamp(inLevel / (double)need, 0, 1);
            if (frac > 0.01) Ui.FillRound(g, new RectangleF(barR.X, barR.Y, Math.Max(8, (float)(barR.Width * frac)), barR.Height), accent, 5);
            Ui.Text(g, "本级 " + inLevel + " / " + need + "，升到下一级还需 " + Math.Max(0, need - inLevel) + " EXP", Ui.F(8.8f), muted, new RectangleF(x, y + 48, lw, 20));
            y += 78;

            void Source(string label, string desc, bool done, string prog)
            {
                Ui.Text(g, (done ? "✓ " : "○ ") + label, Ui.F(10f, true), done ? Color.FromArgb(120, 230, 190) : txt, new RectangleF(x, y, lw * 0.52f, 22));
                Ui.Text(g, prog, Ui.F(9f), done ? Color.FromArgb(120, 230, 190) : muted, new RectangleF(x + lw * 0.52f, y, lw * 0.48f - 10, 22), StringAlignment.Far);
                Ui.Text(g, desc, Ui.F(8.2f), faint, new RectangleF(x, y + 20, lw, 18));
                y += 42;
            }
            Source("活跃天", gv.Bool("todayActive") ? "今日经验已领取" : "每日首次登录自动领取", gv.Bool("todayActive"), gv.Bool("todayActive") ? "已领取" : "待领取");
            Source("好友互发消息", "今日与好友互发 10 条消息 +10 EXP", gv.Bool("todayChat"), gv.Int("chatCount", 0) + " / 10 条");
            Source("每天打开世界", "打开世界满 5 分钟 +10 EXP", gv.Bool("todayWorld"), gv.Int("worldMinutes", 0) + " / 5 分钟");

            Ui.Text(g, "成就  " + unlocked + " / " + total, Ui.F(10.5f, true), txt, new RectangleF(x, y, lw, 22));
            y += 28;
            var abar = new RectangleF(x, y, lw - 10, 10);
            Ui.FillRound(g, abar, Color.FromArgb(60, 255, 255, 255), 5);
            if (unlocked > 0) Ui.FillRound(g, new RectangleF(abar.X, abar.Y, Math.Max(8, abar.Width * unlocked / Math.Max(1, total)), abar.Height), Color.FromArgb(120, 230, 190), 5);
            y += 22;
            var names = new List<string>();
            foreach (var a in gv.Arr("achievements"))
            {
                if (a.Bool("unlocked")) names.Add(a.Str("name", ""));
            }
            Ui.Text(g, names.Count > 0 ? "已解锁：" + string.Join("、", names.Take(8)) + (names.Count > 8 ? " …" : "") : "还没有解锁成就。在「个人主页 → 成长与成就」查看全部 18 项（含隐藏成就）。", Ui.F(8.4f), faint, new RectangleF(x, y, lw, 40));
        }
        else
        {
            Ui.Text(g, App.User is null ? "登录后可查看成长与成就。" : "正在加载成长数据…", Ui.F(10f), muted, new RectangleF(x, y, lw, 24));
        }

        // 右列：未读 & 快捷信息
        var rx = x + lw + 30;
        var ry = top + 30 + 40 + 92 + 22;
        Ui.Text(g, "未读消息", Ui.F(11.5f, true), txt, new RectangleF(rx, ry, lw, 24));
        var uy = ry + 36;
        void Unread(string label, int n, string hint)
        {
            var r = new RectangleF(rx, uy, lw - 6, 62);
            Ui.FillRound(g, r, Color.FromArgb(26, 255, 255, 255), 14);
            Ui.Text(g, label, Ui.F(10.5f, true), txt, new RectangleF(r.X + 18, r.Y + 10, 150, 22));
            Ui.Text(g, n > 0 ? n + " 条未读" : "暂无未读", Ui.F(11f, true), n > 0 ? Color.FromArgb(255, 190, 120) : faint, new RectangleF(r.X + lw - 180, r.Y + 10, 156, 22), StringAlignment.Far);
            Ui.Text(g, hint, Ui.F(8.4f), faint, new RectangleF(r.X + 18, r.Y + 34, lw - 40, 18));
            uy += 72;
        }
        Unread("系统通知", _notifUnread, "举报处理结果、处罚通知、投稿审核等");
        Unread("站内邮件", _mailUnread, "收件箱未读邮件");
        Unread("群组消息", _groupUnread, "加入的群组未读消息");

        // 底部按钮（自绘 + 命中测试）
        var by = top + 660 - 72;
        _rClose = new Rectangle(cx + cw - 44 - 168, by, 168, 42);
        _rOpen = new Rectangle(cx + cw - 44 - 168 - 12 - 168, by, 168, 42);
        using (var bp = Round(new RectangleF(_rClose.X, _rClose.Y, _rClose.Width, _rClose.Height), 12))
        using (var bb = new SolidBrush(Color.FromArgb(104, 142, 255))) g.FillPath(bb, bp);
        Ui.Text(g, "关闭叠加层（Esc）", Ui.F(9.6f, true), Color.White, new RectangleF(_rClose.X, _rClose.Y, _rClose.Width, _rClose.Height), StringAlignment.Center, StringAlignment.Center);
        using (var bp2 = Round(new RectangleF(_rOpen.X, _rOpen.Y, _rOpen.Width, _rOpen.Height), 12))
        using (var bb2 = new SolidBrush(Color.FromArgb(40, 255, 255, 255))) g.FillPath(bb2, bp2);
        Ui.Text(g, "打开主界面", Ui.F(9.6f, true), txt, new RectangleF(_rOpen.X, _rOpen.Y, _rOpen.Width, _rOpen.Height), StringAlignment.Center, StringAlignment.Center);

        // 底部提示
        Ui.Text(g, "提示：叠加页为置顶窗口，可在不退出游戏的情况下查看消息与成长；Shift+Tab 为全局热键（游戏全屏时也可用）。", Ui.F(8.2f), faint, new RectangleF(cx + 44, top + 660 - 38, cw - 88 - 360, 20));
    }

    private static string UserLine()
    {
        var u = App.User;
        if (u is null) return "未登录 · 离线浏览";
        var s = App.DisplayName + "  #" + u.Uid + "  ·  Lv." + u.Level + "  ·  经验 " + u.Experience + " EXP";
        if (u.IsSupport) s += "  ·  Support 支持者";
        return s;
    }

    private static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        var d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
