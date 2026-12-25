using System.Text.Json;

namespace MChub.App.Pages;

/// <summary>联机房间（原生）：创建房间、大厅列表、加入/离开/关闭、我的房间、复制游戏地址。</summary>
public sealed class RoomsPage : PageBase
{
    private List<JsonElement> _lobby = new();
    private List<JsonElement> _mine = new();
    private bool _loaded, _loading;
    private string _error = "";
    private readonly System.Windows.Forms.Timer _hb;
    private bool _createPublic = true;
    private bool _verifyOfficial;

    public RoomsPage(IPageHost host) : base(host)
    {
        _hb = new System.Windows.Forms.Timer { Interval = 30000 };
        _hb.Tick += async (_, _) => await HeartbeatAsync();
    }

    public override void OnShow(object? arg)
    {
        Rebuild();
        _hb.Start();
        _ = RefreshAsync();
    }

    public override void OnHide() => _hb.Stop();

    private async Task HeartbeatAsync()
    {
        if (App.User is null) return;
        foreach (var r in _mine)
        {
            try { await App.Api.SendAsync(HttpMethod.Post, "api/rooms/" + Uri.EscapeDataString(r.Str("id", "")) + "/heartbeat", new { }, timeoutMs: 8000); } catch { }
        }
    }

    private static List<JsonElement> AsList(JsonElement e, string key)
    {
        if (e.ValueKind == JsonValueKind.Array) return e.EnumerateArray().Select(x => x.Clone()).ToList();
        if (e.ValueKind == JsonValueKind.Object)
        {
            var v = e.Get(key);
            if (v is { ValueKind: JsonValueKind.Array }) return v.Value.EnumerateArray().Select(x => x.Clone()).ToList();
        }
        return new();
    }

    private async Task RefreshAsync()
    {
        if (App.User is null) return;
        _loading = true;
        try
        {
            var lb = await App.Api.SendAsync(HttpMethod.Get, "api/rooms");
            _lobby = AsList(lb, "rooms");
            var my = await App.Api.SendAsync(HttpMethod.Get, "api/rooms?scope=mine");
            _mine = AsList(my, "rooms");
            _loaded = true; _error = "";
        }
        catch (ApiException ex) { _error = ex.Message; _loaded = true; }
        catch (Exception ex) { _error = "加载失败：" + ex.Message; _loaded = true; }
        _loading = false;
        if (Visible) Rebuild();
    }

    protected override void Build()
    {
        var w = PW;
        _y = Head("MCHUB · 联机房间", "联机房间", "创建房间，把地址发给朋友，一起进入 Minecraft 世界。") + 2;

        if (App.User is null)
        {
            var c = Card(PX, _y, w, 170);
            c.Paint += (_, e) => { var p = ThemeManager.Pal; var g = e.Graphics; Ui.Text(g, "登录后创建或加入联机房间", Ui.F(14f, true), p.Text, new RectangleF(0, 36, c.Width, 30), StringAlignment.Center); Ui.Text(g, "房间需要 MChub 账号，登录后即可与好友一起联机。", Ui.F(9.4f), p.Muted, new RectangleF(0, 70, c.Width, 24), StringAlignment.Center); };
            var b = Btn("登录 / 注册", UiKind.Primary, 38, "lock", 130);
            b.Location = new Point(w / 2 + PX - 65, _y + 106);
            b.Click += (_, _) => Host.ShowLogin();
            Controls.Add(b);
            b.BringToFront();
            _y += 170 + 20; SetContentHeight(_y); return;
        }

        if (_error.Length > 0) Lbl("加载房间失败：" + _error, 9.6f, false, DangerC, PX, _y, w, 24);

        // 创建房间
        int cw = Math.Min(680, w);
        var cc = Card(PX, _y, cw, 268);
        cc.Controls.Add(new Label { Text = "创建房间", Font = Ui.F(11f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(20, 12), Size = new Size(300, 24), UseMnemonic = false });
        var nameIn = new UiInput("房间名（1~32 字符）", 36, false, 300) { Location = new Point(20, 46), Size = new Size(320, 36) };
        cc.Controls.Add(nameIn);
        var modePub = Btn("大厅公开", UiKind.Primary, 34, "", 0);
        var modeFriend = Btn("好友房", UiKind.Secondary, 34, "", 0);
        modePub.Location = new Point(352, 47); modeFriend.Location = new Point(352 + modePub.Width + 6, 47);
        modePub.Click += (_, _) => { _createPublic = true; Rebuild(); };
        modeFriend.Click += (_, _) => { _createPublic = false; Rebuild(); };
        cc.Controls.Add(modePub); cc.Controls.Add(modeFriend);
        cc.Controls.Add(new Label { Text = "模式：" + (_createPublic ? "大厅公开（所有人可见）" : "好友房（仅成员可见）"), Font = Ui.F(8.8f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, 88), Size = new Size(400, 20), UseMnemonic = false });
        var addrIn = new UiInput("游戏地址（例如 127.0.0.1:25565，可留空）", 36, false, 300) { Location = new Point(20, 118), Size = new Size(420, 36) };
        cc.Controls.Add(addrIn);
        var maxIn = new UiInput("最大人数 2~32（默认 8）", 36, false, 140) { Location = new Point(452, 118), Size = new Size(150, 36), Value = "8" };
        cc.Controls.Add(maxIn);
        var official = new UiToggle(_verifyOfficial) { Location = new Point(20, 168) };
        official.CheckedChanged += (_, _) => _verifyOfficial = official.Checked;
        cc.Controls.Add(official);
        cc.Controls.Add(new Label { Text = "仅允许正版（微软登录）玩家加入（友好限制）", Font = Ui.F(9.2f), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(52, 172), Size = new Size(380, 22), UseMnemonic = false });
        var create = Btn("创建房间", UiKind.Primary, 38, "add", 120);
        create.Location = new Point(20, 210);
        create.Click += async (_, _) =>
        {
            var name = nameIn.Value.Trim();
            if (name.Length < 1 || name.Length > 32) { Toast("房间名长度需为 1~32 个字符。", "error"); return; }
            if (!int.TryParse(maxIn.Value.Trim(), out var mp)) mp = 8;
            mp = Math.Clamp(mp, 2, 32);
            try
            {
                await App.Api.SendAsync(HttpMethod.Post, "api/rooms", new { name, mode = _createPublic ? "public" : "friend", password = (string?)null, verifyOfficial = _verifyOfficial, maxPlayers = mp, gameAddress = addrIn.Value.Trim(), accountMode = "offline" });
                Toast("房间已创建：" + name, "success");
                nameIn.Value = "";
                await RefreshAsync();
            }
            catch (ApiException ex) { Toast(ex.Message, "error"); }
            catch (Exception ex) { Toast("创建失败：" + ex.Message, "error"); }
        };
        var refresh = Btn("刷新大厅", UiKind.Secondary, 38, "refresh");
        refresh.Location = new Point(20 + create.Width + 8, 210);
        refresh.Click += async (_, _) => await RefreshAsync();
        cc.Controls.Add(create); cc.Controls.Add(refresh);
        _y += 268 + 14;

        // 我的房间
        int mh = 56 + Math.Max(1, _mine.Count) * 64;
        var mc = Card(PX, _y, w, mh);
        mc.Controls.Add(new Label { Text = "我的房间（" + _mine.Count + "）", Font = Ui.F(11f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(20, 12), Size = new Size(300, 24), UseMnemonic = false });
        if (_mine.Count == 0)
            mc.Controls.Add(new Label { Text = "你还没有加入任何房间。", Font = Ui.F(9.2f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, 46), Size = new Size(400, 22), UseMnemonic = false });
        int my = 44;
        foreach (var r in _mine)
        {
            var rid = r.Str("id", "");
            var rname = r.Str("name", "?");
            var addr = r.Str("gameAddress", "");
            var ownerName = r.Str("ownerName", "?");
            var isOwner = r.Str("ownerId", "") == App.User.Id.ToString();
            var cnt = r.Int("memberCount", 0); var maxp = r.Int("maxPlayers", 8);
            mc.Controls.Add(new Label { Text = rname + "  ·  " + ownerName + "  ·  " + cnt + "/" + maxp + "  ·  " + (addr.Length > 0 ? addr : "未填写地址"), Font = Ui.F(10f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(20, my + 8), Size = new Size(w - 380, 24), UseMnemonic = false });
            var copy = Btn("复制地址", UiKind.Secondary, 32, "copy");
            copy.Location = new Point(w - 350, my + 4);
            copy.Click += (_, _) =>
            {
                try { if (addr.Length > 0) { Clipboard.SetText(addr); Toast("已复制游戏地址：" + addr, "success"); } else { Clipboard.SetText(rid); Toast("未填写游戏地址，已复制房间 ID。", "info"); } }
                catch { Toast("复制失败。", "error"); }
            };
            var leave = Btn(isOwner ? "关闭房间" : "离开房间", UiKind.Ghost, 32, "", 0);
            leave.Location = new Point(w - 350 + copy.Width + 6, my + 4);
            leave.Click += async (_, _) =>
            {
                if (isOwner)
                {
                    if (!Host.Confirm("关闭房间", "关闭后所有成员都会被移出房间，确定关闭「" + rname + "」吗？", "关闭房间", true)) return;
                }
                else if (!Host.Confirm("离开房间", "确定离开「" + rname + "」吗？", "离开", false)) return;
                try
                {
                    await App.Api.SendAsync(HttpMethod.Post, "api/rooms/" + Uri.EscapeDataString(rid) + (isOwner ? "/close" : "/leave"), new { });
                    Toast(isOwner ? "房间已关闭。" : "已离开房间。", "success");
                    await RefreshAsync();
                }
                catch (ApiException ex) { Toast(ex.Message, "error"); }
                catch (Exception ex) { Toast("操作失败：" + ex.Message, "error"); }
            };
            mc.Controls.Add(copy); mc.Controls.Add(leave);
            my += 64;
        }
        _y += mh + 14;

        // 大厅房间
        int lh = 56 + Math.Max(1, _lobby.Count) * 58;
        var lc = Card(PX, _y, w, lh);
        lc.Controls.Add(new Label { Text = "大厅房间（公开）", Font = Ui.F(11f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(20, 12), Size = new Size(300, 24), UseMnemonic = false });
        if (_lobby.Count == 0)
            lc.Controls.Add(new Label { Text = _loading ? "正在加载房间…" : "大厅暂时没有公开房间。", Font = Ui.F(9.2f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, 46), Size = new Size(400, 22), UseMnemonic = false });
        int ly = 44;
        foreach (var r in _lobby)
        {
            var rid = r.Str("id", "");
            var rname = r.Str("name", "?");
            var ownerName = r.Str("ownerName", "?");
            var hasPwd = r.Bool("hasPassword");
            var cnt = r.Int("memberCount", 0); var maxp = r.Int("maxPlayers", 8);
            var addr = r.Str("gameAddress", "");
            var full = cnt >= maxp;
            lc.Controls.Add(new Label { Text = rname, Font = Ui.F(10f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(20, ly + 6), Size = new Size(300, 22), UseMnemonic = false });
            lc.Controls.Add(new Label { Text = "房主 " + ownerName + " · " + cnt + "/" + maxp + (hasPwd ? " · 密码房" : "") + (addr.Length > 0 ? " · " + addr : ""), Font = Ui.F(8.6f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, ly + 28), Size = new Size(w - 180, 20), UseMnemonic = false });
            var join = Btn(full ? "已满" : (hasPwd ? "输入密码加入" : "加入房间"), UiKind.Primary, 32, "", 0);
            join.Enabled = !full;
            join.Location = new Point(w - join.Width - 20, ly + 10);
            var roomCapture = r;
            join.Click += async (_, _) =>
            {
                string? pwd = null;
                if (hasPwd)
                {
                    pwd = Host.Prompt("加入房间", "请输入房间密码：", "", true);
                    if (pwd is null) return;
                }
                try
                {
                    await App.Api.SendAsync(HttpMethod.Post, "api/rooms/" + Uri.EscapeDataString(rid) + "/join", new { password = pwd, accountMode = "offline" });
                    Toast("已加入房间：" + rname, "success");
                    await RefreshAsync();
                }
                catch (ApiException ex) { Toast(ex.Message, "error"); }
                catch (Exception ex) { Toast("加入失败：" + ex.Message, "error"); }
            };
            lc.Controls.Add(join);
            ly += 58;
        }
        _y += lh + 16;
        SetContentHeight(_y);
    }
}
