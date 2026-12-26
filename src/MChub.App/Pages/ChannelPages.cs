using System.Globalization;
using System.Text.Json;

namespace MChub.App.Pages;

/// <summary>邮箱 / 贴吧 / 交友广场：原生占位页（与 v6.x 一致，仅 UI）。</summary>
public abstract class PlaceholderChannelPage : PageBase
{
    private readonly string _eyebrow, _title, _sub, _glyph;

    protected PlaceholderChannelPage(IPageHost host, string eyebrow, string title, string sub, string glyph) : base(host)
    {
        _eyebrow = eyebrow; _title = title; _sub = sub; _glyph = glyph;
    }

    protected override void Build()
    {
        var w = PW;
        _y = Head(_eyebrow, _title, _sub) + 6;
        var c = Card(PX, _y, w, 250);
        c.Paint += (_, e) =>
        {
            var p = ThemeManager.Pal; var g = e.Graphics;
            var cx = c.Width / 2f;
            var circ = new RectangleF(cx - 36, 34, 72, 72);
            Ui.FillRound(g, circ, p.AccentSoft, 36);
            Ui.Text(g, Ui.Glyph(_glyph), Ui.IconF(20f), p.Accent, circ, StringAlignment.Center);
            Ui.Text(g, "即将上线", Ui.F(14f, true), p.Text, new RectangleF(0, 124, c.Width, 30), StringAlignment.Center);
            Ui.Text(g, _sub, Ui.F(9.6f), p.Muted, new RectangleF(0, 160, c.Width, 26), StringAlignment.Center);
            Ui.Text(g, "这个频道目前只做了界面占位；等后端接口准备好后，这里会变成真正的社区功能。", Ui.F(9f), p.Faint, new RectangleF(0, 196, c.Width, 24), StringAlignment.Center);
        };
        _y += 250 + 20;
        var back = Btn("返回启动台", UiKind.Secondary, 36, "home");
        Add(back, PX, _y, 140, 36);
        back.Click += (_, _) => Host.Navigate("start");
        _y += 36 + 24;
        SetContentHeight(_y);
    }
}

/// <summary>邮箱：系统公告 + 我的站内通知（v7.2）。</summary>
public sealed class MailPage : PageBase
{
    private readonly List<JsonElement> _ann = new();
    private readonly List<JsonElement> _notes = new();
    private int _unread;
    private bool _loading;
    private bool _loaded;
    private string _error = "";

    public MailPage(IPageHost host) : base(host) { }

    public override void OnShow(object? arg = null)
    {
        base.OnShow(arg);
        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (_loading) return;
        _loading = true;
        _error = "";
        try
        {
            try
            {
                _ann.Clear();
                _ann.AddRange(AsList(await App.Api.SendAsync(HttpMethod.Get, "api/announcements", auth: false), "items"));
            }
            catch { }
            if (App.User is not null)
            {
                var data = await App.Api.SendAsync(HttpMethod.Get, "api/notifications");
                _notes.Clear();
                _notes.AddRange(AsList(data, "items"));
                _unread = Int(data, "unread");
            }
            else
            {
                _notes.Clear();
                _unread = 0;
            }
            _loaded = true;
        }
        catch (Exception ex)
        {
            _error = ex.Message;
            _loaded = true;
        }
        finally
        {
            _loading = false;
        }
        try { Rebuild(); } catch { }
    }

    private static List<JsonElement> AsList(JsonElement e, string? prop = null)
    {
        if (prop is not null)
        {
            if (!e.TryGetProperty(prop, out e)) return new List<JsonElement>();
        }
        return e.ValueKind == JsonValueKind.Array ? e.EnumerateArray().ToList() : new List<JsonElement>();
    }

    private static string Str(JsonElement e, string n) =>
        e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static int Int(JsonElement e, string n) =>
        e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : 0;

    private static string TimeText(JsonElement e, string n)
    {
        if (e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String &&
            DateTimeOffset.TryParse(v.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var t))
        {
            var local = t.ToLocalTime();
            return local.ToString("yyyy-MM-dd HH:mm");
        }
        return "";
    }

    private static int Lines(string text, int charsPerLine) =>
        Math.Max(1, (int)Math.Ceiling(text.Length / (double)Math.Max(8, charsPerLine)));

    protected override void Build()
    {
        var w = PW;
        _y = Head("MCHUB · 邮箱", I18n.T("nav.mail"), I18n.T("channel.mailSub"));
        var refresh = Btn("刷新", UiKind.Secondary, 36, "refresh");
        Add(refresh, PX + w - 110, _y - 44, 110, 36);
        refresh.Click += async (_, _) => await LoadAsync();

        if (_loading && !_loaded)
        {
            _y += 4;
            var loadingCard = Card(PX, _y, w, 120);
            loadingCard.Paint += (_, e) => Ui.Text(e.Graphics, "正在加载邮箱内容…", Ui.F(10f), ThemeManager.Pal.Muted, new RectangleF(0, 46, loadingCard.Width, 26), StringAlignment.Center);
            _y += 120 + 18;
            SetContentHeight(_y);
            return;
        }

        if (_error.Length > 0 && _ann.Count == 0 && _notes.Count == 0)
        {
            _y += 4;
            var errCard = Card(PX, _y, w, 120);
            errCard.Paint += (_, e) => Ui.Text(e.Graphics, "加载失败：" + _error, Ui.F(10f), ThemeManager.Pal.Danger, new RectangleF(20, 46, errCard.Width - 40, 26), StringAlignment.Center);
            _y += 120 + 18;
            SetContentHeight(_y);
            return;
        }

        // 系统公告
        _y += 2;
        var annTitle = "系统公告 · " + _ann.Count;
        using (var f = Ui.F(11f, true)) Ui.Text(CreateGraphics(), annTitle, f, ThemeManager.Pal.Text, new RectangleF(PX, _y, w, 24));
        _y += 34;
        if (_ann.Count == 0)
        {
            var c0 = Card(PX, _y, w, 74);
            c0.Paint += (_, e) => Ui.Text(e.Graphics, "暂无系统公告。", Ui.F(9.6f), ThemeManager.Pal.Muted, new RectangleF(0, 26, c0.Width, 24), StringAlignment.Center);
            _y += 74 + 14;
        }
        else
        {
            int cpl = Math.Max(24, (w - 64) / 13);
            foreach (var a in _ann)
            {
                var title = Str(a, "title");
                var body = Str(a, "body");
                var by = Str(a, "createdByName");
                var when = TimeText(a, "createdAt");
                int lines = Lines(body, cpl);
                int h = 56 + lines * 22 + 14;
                var ca = Card(PX, _y, w, h);
                ca.Paint += (_, e) =>
                {
                    var g = e.Graphics; var p = ThemeManager.Pal;
                    using var ft = Ui.F(11f, true);
                    using var fb = Ui.F(9.6f);
                    using var fm = Ui.F(8.6f);
                    Ui.Text(g, title, ft, p.Text, new RectangleF(24, 14, ca.Width - 220, 26));
                    Ui.Text(g, (by.Length > 0 ? by + " · " : "") + when, fm, p.Faint, new RectangleF(24, 14, ca.Width - 48, 24), StringAlignment.Far);
                    Ui.Text(g, body, fb, p.Muted, new RectangleF(24, 46, ca.Width - 48, h - 56));
                };
                _y += h + 12;
            }
        }

        // 我的通知
        _y += 10;
        var noteTitle = App.User is null ? "我的通知" : "我的通知 · 未读 " + _unread + " / 共 " + _notes.Count;
        using (var f = Ui.F(11f, true)) Ui.Text(CreateGraphics(), noteTitle, f, ThemeManager.Pal.Text, new RectangleF(PX, _y, w - 130, 24));
        _y += 34;
        if (App.User is null)
        {
            var c1 = Card(PX, _y, w, 120);
            c1.Paint += (_, e) =>
            {
                var g = e.Graphics; var p = ThemeManager.Pal;
                using var f1 = Ui.F(10.5f, true);
                using var f2 = Ui.F(9.2f);
                Ui.Text(g, "登录后查看我的通知", f1, p.Text, new RectangleF(0, 26, c1.Width, 26), StringAlignment.Center);
                Ui.Text(g, "举报处理结果、标语投稿审核结果等站内通知会出现在这里。", f2, p.Muted, new RectangleF(0, 58, c1.Width, 24), StringAlignment.Center);
            };
            var login = Btn("登录 / 注册", UiKind.Primary, 36, "login");
            Add(login, PX + w / 2 - 70, _y + 78, 140, 36);
            login.Click += (_, _) => Host.ShowLogin();
            _y += 120 + 14;
        }
        else if (_notes.Count == 0)
        {
            var c2 = Card(PX, _y, w, 74);
            c2.Paint += (_, e) => Ui.Text(e.Graphics, "暂无通知。", Ui.F(9.6f), ThemeManager.Pal.Muted, new RectangleF(0, 26, c2.Width, 24), StringAlignment.Center);
            _y += 74 + 14;
        }
        else
        {
            if (_unread > 0)
            {
                var readAll = Btn("全部标为已读", UiKind.Secondary, 32, "check");
                Add(readAll, PX + w - 140, _y - 40, 140, 32);
                readAll.Click += async (_, _) =>
                {
                    try
                    {
                        await App.Api.SendAsync(HttpMethod.Post, "api/notifications/read", new { ids = (List<Guid>?)null });
                        Toast("已全部标为已读", "success");
                        await LoadAsync();
                    }
                    catch (Exception ex) { Toast(ex.Message, "error"); }
                };
            }
            int cpl = Math.Max(24, (w - 180) / 13);
            foreach (var n in _notes)
            {
                var id = Str(n, "id");
                var title = Str(n, "title");
                var body = Str(n, "body");
                var when = TimeText(n, "createdAt");
                var readAt = Str(n, "readAt");
                bool unread = readAt.Length == 0;
                int lines = Lines(body, cpl);
                int h = 50 + lines * 22 + 14;
                var cn = Card(PX, _y, w, h);
                cn.Paint += (_, e) =>
                {
                    var g = e.Graphics; var p = ThemeManager.Pal;
                    using var ft = Ui.F(10.6f, true);
                    using var fb = Ui.F(9.4f);
                    using var fm = Ui.F(8.6f);
                    if (unread)
                    {
                        using var dot = new SolidBrush(p.Accent);
                        g.FillEllipse(dot, 22, 22, 9, 9);
                    }
                    Ui.Text(g, title, ft, unread ? p.Text : p.Muted, new RectangleF(40, 12, cn.Width - 180, 26));
                    Ui.Text(g, when, fm, p.Faint, new RectangleF(24, 12, cn.Width - 110, 24), StringAlignment.Far);
                    Ui.Text(g, body, fb, p.Muted, new RectangleF(40, 42, cn.Width - 64, h - 50));
                };
                if (unread)
                {
                    var mark = new UiButton("标为已读", "check", UiKind.Ghost, 30, 94) { Width = 94 };
                    Add(mark, PX + w - 108, _y + 8, 94, 30);
                    var nid = id;
                    mark.Click += async (_, _) =>
                    {
                        try
                        {
                            await App.Api.SendAsync(HttpMethod.Post, "api/notifications/read", new { ids = new List<Guid> { Guid.Parse(nid) } });
                            await LoadAsync();
                        }
                        catch (Exception ex) { Toast(ex.Message, "error"); }
                    };
                }
                _y += h + 12;
            }
        }

        _y += 10;
        SetContentHeight(_y);
    }
}

public sealed class ForumPage : PlaceholderChannelPage
{
    public ForumPage(IPageHost host) : base(host, "MCHUB · 贴吧", I18n.T("nav.forum"), I18n.T("channel.forumSub"), "edit") { }
}

public sealed class PlazaPage : PlaceholderChannelPage
{
    public PlazaPage(IPageHost host) : base(host, "MCHUB · 交友广场", I18n.T("nav.plaza"), I18n.T("channel.plazaSub"), "heart") { }
}
