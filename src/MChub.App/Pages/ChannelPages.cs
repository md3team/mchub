namespace MChub.App.Pages;

/// <summary>贴吧 / 交友广场：原生占位页（v8.0.0 起由社交页 / 贴吧页替代）。</summary>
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

/// <summary>贴子广场（原贴吧）：占位（v8.0.0 P0 仅预留入口，P2 实现）。</summary>
public sealed class ForumPage : PlaceholderChannelPage
{
    public ForumPage(IPageHost host) : base(host, "MCHUB · 贴子广场", "贴子广场", "玩家交流、经验分享与问答的社区版块，即将上线。", "edit") { }
}

/// <summary>交友广场（旧入口）：转到社交页的群组。</summary>
public sealed class PlazaPage : PlaceholderChannelPage
{
    public PlazaPage(IPageHost host) : base(host, "MCHUB · 交友广场", "交友广场", "交友广场已并入「社交 · 群组」：大群「交友广场」对所有玩家开放，已自动加入。", "people") { }
}

/// <summary>MC 新闻：占位（v8.0.0 P0 仅预留入口，P2 实现官方号与资讯流）。</summary>
public sealed class NewsPage : PlaceholderChannelPage
{
    public NewsPage(IPageHost host) : base(host, "MCHUB · MC 新闻", "MC 新闻", "MChub 官方号与 MC 社区资讯流，即将上线。", "globe") { }

    protected override void Build()
    {
        base.Build();
    }
}
