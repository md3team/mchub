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

public sealed class MailPage : PlaceholderChannelPage
{
    public MailPage(IPageHost host) : base(host, "MCHUB · 邮箱", I18n.T("nav.mail"), I18n.T("channel.mailSub"), "mail") { }
}

public sealed class ForumPage : PlaceholderChannelPage
{
    public ForumPage(IPageHost host) : base(host, "MCHUB · 贴吧", I18n.T("nav.forum"), I18n.T("channel.forumSub"), "edit") { }
}

public sealed class PlazaPage : PlaceholderChannelPage
{
    public PlazaPage(IPageHost host) : base(host, "MCHUB · 交友广场", I18n.T("nav.plaza"), I18n.T("channel.plazaSub"), "heart") { }
}
