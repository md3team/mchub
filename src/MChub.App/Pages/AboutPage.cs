namespace MChub.App.Pages;

/// <summary>关于 MChub 与 MD3 团队。</summary>
public sealed class AboutPage : PageBase
{
    public AboutPage(IPageHost host) : base(host) { }

    protected override void Build()
    {
        var w = PW;
        _y = Head("关于 MCHUB", "关于 MChub", "一个由 MD3 团队与社区共同打磨的 Minecraft 启动器。") + 4;

        // 顶部 hero 卡片
        var hero = Card(PX, _y, w, 148);
        hero.Paint += (_, e) =>
        {
            var p = ThemeManager.Pal; var g = e.Graphics;
            Ui.Text(g, "MChub " + MainForm.AppVersion, Ui.F(20f, true), p.Text, new RectangleF(24, 22, 400, 40));
            Ui.Text(g, "Minecraft 桌面启动器 · 原生重写版（v7.0）", Ui.F(10f), p.Muted, new RectangleF(24, 66, 500, 24));
            using var f = Ui.F(8.6f, true);
            var chips = new[] { "开源", "AI 辅助", "遵循 PCL 协议", "蓝白主题", "四语支持" };
            float cx = 24;
            foreach (var t in chips)
            {
                var sz = g.MeasureString(t, f);
                var rect = new RectangleF(cx, 100, sz.Width + 18, 24);
                Ui.FillRound(g, rect, p.AccentSoft, 12);
                Ui.Text(g, t, f, p.Accent, rect, StringAlignment.Center);
                cx += rect.Width + 8;
            }
            // 右侧 Logo 圆角块
            var lr = new RectangleF(w - 126, 26, 96, 96);
            using var br = new System.Drawing.Drawing2D.LinearGradientBrush(lr, p.Accent, p.Accent2, 45f);
            g.FillPath(br, Ui.Round(lr, 24));
            Ui.Text(g, "M", Ui.F(30f, true), Color.White, lr, StringAlignment.Center);
        };
        _y += 160;

        // 简介 + 方针
        int colW = (w - 14) / 2;
        var intro = TextCard("简介",
            "MChub 是一款面向 Minecraft 玩家的启动器：下载、安装、启动、联机、好友与社区功能都在同一个清爽的界面里。\r\n\r\n" +
            "启动器绝大部分由 AI 生成，代码与设计遵循龙腾猫跃的 PCL 启动器开源协议（部分代码），并已在 GitHub 上开源。\r\n\r\n" +
            "我们使用 AI：DeepSeek API 参与创作与开发，让一个小团队也能把想法落地。", PX, _y, colW, 260);
        var policy = Card(PX + colW + 14, _y, w - colW - 14, 260);
        policy.Paint += (_, e) =>
        {
            var p = ThemeManager.Pal; var g = e.Graphics;
            Ui.Text(g, "方针", Ui.F(11.5f, true), p.Text, new RectangleF(20, 14, 300, 26));
            Ui.Text(g, "发现 · 提问 · 解决 · 免费 · 开源", Ui.F(9f), p.Muted, new RectangleF(20, 40, 300, 20));
            var items = new[] { ("发现", "发现玩家的需求。"), ("提问", "询问玩家的想法。"), ("解决", "解决玩家的问题。"), ("免费", "免费向玩家开放。"), ("开源", "开源与社区共同进步。") };
            int y0 = 72;
            for (int i = 0; i < items.Length; i++)
            {
                var r = new RectangleF(20 + (i % 2) * ((policy.Width - 50) / 2), y0 + (i / 2) * 54, (policy.Width - 54) / 2, 46);
                Ui.FillRound(g, r, p.CardAlt, 10);
                var num = new RectangleF(r.X + 8, r.Y + 9, 24, 24);
                Ui.FillRound(g, num, p.AccentSoft, 8);
                Ui.Text(g, (i + 1).ToString(), Ui.F(8.5f, true), p.Accent, num, StringAlignment.Center);
                Ui.Text(g, items[i].Item1, Ui.F(9.5f, true), p.Text, new RectangleF(r.X + 40, r.Y + 6, r.Width - 46, 20));
                Ui.Text(g, items[i].Item2, Ui.F(8.4f), p.Muted, new RectangleF(r.X + 40, r.Y + 24, r.Width - 46, 18));
            }
        };
        _y += 274;

        // 愿景 + 团队
        var wish = TextCard("愿望",
            "我们衷心希望 MChub 能越来越好，MD3 团队能越来越好，Minecraft 能越来越好，游戏社区能越来越好，世界能越来越好。", PX, _y, colW, 120);
        var team = Card(PX + colW + 14, _y, w - colW - 14, 300);
        team.Paint += (_, e) =>
        {
            var p = ThemeManager.Pal; var g = e.Graphics;
            Ui.Text(g, "MD3 团队 · 成员介绍", Ui.F(11.5f, true), p.Text, new RectangleF(20, 14, 340, 26));
            Ui.Text(g, "一个从开发一线退下来、领导 MD3 团队的小队。", Ui.F(8.8f), p.Muted, new RectangleF(20, 40, 360, 20));
            var rows = new (string Role, string Name, string Intro)[]
            {
                ("美术", "HLYOYO", "一个人干三个人的活（会乱拉人的）"),
                ("开发", "MRRKY", "最不会写代码的人"),
                ("宣发", "xiaoxiao_maodie", "喜欢搞蛋的吉祥物"),
                ("文案", "一定是米**干的", "如同米昆木"),
                ("开发", "铝合金", "负责 MChub 开发（杂活全干）"),
                ("老大", "Kuaite15", "从开发一线退下来，负责领导 MD3 团队"),
            };
            int yy = 72;
            foreach (var (role, name, intro) in rows)
            {
                Ui.FillRound(g, new RectangleF(20, yy, 44, 24), p.CardAlt, 8);
                Ui.Text(g, role, Ui.F(8.4f, true), p.Accent, new RectangleF(20, yy, 44, 24), StringAlignment.Center);
                Ui.Text(g, name, Ui.F(9.6f, true), p.Text, new RectangleF(74, yy, 140, 24));
                Ui.Text(g, intro, Ui.F(8.8f), p.Muted, new RectangleF(214, yy, team.Width - 234, 24));
                yy += 32;
            }
        };
        _y += 300 + 18;

        // 底部信息
        var foot = Card(PX, _y, w, 92);
        foot.Paint += (_, e) =>
        {
            var p = ThemeManager.Pal; var g = e.Graphics;
            Ui.Text(g, "MChub 原生桌面版 " + MainForm.AppVersion + " · MD3 团队 · 内部资料，请勿外传", Ui.F(9f), p.Muted, new RectangleF(20, 14, w - 40, 22));
            Ui.Text(g, "源码仓库：https://github.com/md3team/mchub    官方服务器：http://189.24.77.6:8099", Ui.F(9f), p.Muted, new RectangleF(20, 40, w - 40, 22));
            Ui.Text(g, "本软件与 Mojang / Microsoft 无关联；Minecraft 版权归 Mojang / Microsoft 所有，请使用正版账号游玩。", Ui.F(8.6f), p.Faint, new RectangleF(20, 64, w - 40, 20));
        };
        _y += 92 + 24;
        SetContentHeight(_y);
    }
}
