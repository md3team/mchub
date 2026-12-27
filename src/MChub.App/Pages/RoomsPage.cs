using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;

namespace MChub.App.Pages;

/// <summary>
/// 联机房间（v9）：联机大厅 / 好友联机 / 创建房间 / 本地联机 / 联机设置 五个子页，
/// 外加房间详情页（成员列表、地址复制、P2P 中转隧道开关 / 加入隧道）。
/// </summary>
public sealed class RoomsPage : PageBase
{
    private string _sub = "lobby";
    private List<JsonElement> _lobby = new();
    private List<JsonElement> _friends = new();
    private List<JsonElement> _mine = new();
    private JsonElement? _detail;
    private string _detailId = "";
    private string _detailError = "";
    private bool _loadingDetail;
    private bool _loaded, _loading;
    private string _error = "";
    private readonly System.Windows.Forms.Timer _hb;

    // 大厅筛选
    private string _filter = "";

    // 创建房间表单
    private string _cMode = "public";
    private bool _cOfficial;
    private string _cVersion = "";

    // 本地隧道
    private string _tunnelMsg = "";
    private string _tunnelRoom = "";

    public RoomsPage(IPageHost host) : base(host)
    {
        _cOfficial = App.Store.Settings.RoomDefaultVerifyOfficial;
        _hb = new System.Windows.Forms.Timer { Interval = 30000 };
        _hb.Tick += async (_, _) => await HeartbeatAsync();
    }

    public override void OnShow(object? arg)
    {
        if (arg is string s && Guid.TryParse(s, out _)) { _detailId = s; _detail = null; _detailError = ""; }
        Rebuild();
        _hb.Start();
        _ = RefreshAsync();
        if (_detailId.Length > 0) _ = LoadDetailAsync(_detailId);
    }

    public override void OnHide()
    {
        _hb.Stop();
        TunnelClient.StopAll();
    }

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
            try
            {
                var fr = await App.Api.SendAsync(HttpMethod.Get, "api/rooms?scope=friends");
                _friends = AsList(fr, "rooms");
            }
            catch { _friends = new(); }
            _loaded = true; _error = "";
        }
        catch (ApiException ex) { _error = ex.Message; _loaded = true; }
        catch (Exception ex) { _error = "加载失败：" + ex.Message; _loaded = true; }
        _loading = false;
        if (Visible) Rebuild();
    }

    private async Task LoadDetailAsync(string id)
    {
        _loadingDetail = true;
        try
        {
            var res = await App.Api.SendAsync(HttpMethod.Get, "api/rooms/" + Uri.EscapeDataString(id), timeoutMs: 10000);
            _detail = res; _detailError = "";
        }
        catch (ApiException ex) { _detail = null; _detailError = ex.Message; }
        catch (Exception ex) { _detail = null; _detailError = "加载失败：" + ex.Message; }
        _loadingDetail = false;
        if (Visible && _detailId == id) Rebuild();
    }

    private void OpenDetail(string id)
    {
        _detailId = id; _detail = null; _detailError = ""; _loadingDetail = true;
        Rebuild();
        _ = LoadDetailAsync(id);
    }

    private void CloseDetail()
    {
        _detailId = ""; _detail = null; _detailError = "";
        TunnelClient.StopAll(); _tunnelMsg = "";
        Rebuild();
        _ = RefreshAsync();
    }

    private async Task JoinAsync(JsonElement r)
    {
        if (App.User is null) return;
        var rid = r.Str("id", "");
        var rname = r.Str("name", "?");
        string? pwd = null;
        if (r.Bool("hasPassword"))
        {
            pwd = Host.Prompt("加入房间", "请输入房间密码：", "", true);
            if (pwd is null) return;
        }
        try
        {
            var res = await App.Api.SendAsync(HttpMethod.Post, "api/rooms/" + Uri.EscapeDataString(rid) + "/join", new { password = pwd, accountMode = "offline" });
            Toast("已加入房间：" + rname, "success");
            _detail = res; _detailId = rid; _detailError = "";
            await RefreshAsync();
            if (Visible) Rebuild();
        }
        catch (ApiException ex) { Toast(ex.Message, "error"); }
        catch (Exception ex) { Toast("加入失败：" + ex.Message, "error"); }
    }

    // ===================================================================== Build
    protected override void Build()
    {
        var w = PW;
        var sub = _detailId.Length > 0 ? "房间详情" : (_sub switch { "friends" => "好友联机", "create" => "创建房间", "local" => "本地联机", "settings" => "联机设置", _ => "联机大厅" });
        _y = Head("MCHUB · 联机房间", "联机房间 · " + sub, "联机大厅 / 好友联机 / 创建房间 / 本地联机 / 联机设置 —— 把房间地址发给朋友，一起进入 Minecraft 世界。") + 2;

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

        if (_detailId.Length > 0 && _sub != "create") { BuildDetail(w); return; }

        // 顶部 5 个子页签
        var tabs = new (string Id, string Label)[] { ("lobby", "联机大厅"), ("friends", "好友联机"), ("create", "创建房间"), ("local", "本地联机"), ("settings", "联机设置") };
        var tx = PX;
        foreach (var t in tabs)
        {
            var id = t.Id;
            var tb = Btn(t.Label, _sub == id ? UiKind.Primary : UiKind.Secondary, 36, "", 0);
            tb.Location = new Point(tx, _y);
            tb.Click += (_, _) =>
            {
                if (_sub == id) return;
                _sub = id; _error = ""; _detailId = ""; _detail = null;
                Rebuild();
                if (id is "lobby" or "friends") _ = RefreshAsync();
            };
            Controls.Add(tb);
            tx += tb.Width + 8;
        }
        _y += 46;
        if (_error.Length > 0) { Lbl("加载房间失败：" + _error, 9.6f, false, DangerC, PX, _y, w, 24); _y += 30; }

        switch (_sub)
        {
            case "friends": BuildFriends(w); break;
            case "create": BuildCreate(w); break;
            case "local": BuildLocal(w); break;
            case "settings": BuildSettings(w); break;
            default: BuildLobby(w); break;
        }
        SetContentHeight(_y);
    }

    // ------------------------------------------------------------------ 联机大厅
    private void BuildLobby(int w)
    {
        // 我的房间
        if (_mine.Count > 0)
        {
            var mh = 56 + _mine.Count * 62;
            var mc = Card(PX, _y, w, mh);
            mc.Controls.Add(new Label { Text = "我的房间（" + _mine.Count + "）", Font = Ui.F(11f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(20, 12), Size = new Size(300, 24), UseMnemonic = false });
            var my = 46;
            foreach (var r in _mine)
            {
                var rid = r.Str("id", "");
                var rname = r.Str("name", "?");
                var cnt = r.Int("memberCount", 0); var maxp = r.Int("maxPlayers", 8);
                mc.Controls.Add(new Label { Text = rname + "  ·  " + OwnerText(r) + "  ·  " + cnt + "/" + maxp + (r.Bool("tunnelEnabled") ? "  ·  P2P 中转已开启" : ""), Font = Ui.F(9.8f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(20, my + 8), Size = new Size(w - 200, 24), UseMnemonic = false });
                var enter = Btn("进入", UiKind.Primary, 32, "", 80);
                enter.Location = new Point(w - 104, my + 4);
                enter.Click += (_, _) => OpenDetail(rid);
                mc.Controls.Add(enter);
                my += 62;
            }
            _y += mh + 14;
        }

        // 刷新 / 筛选
        var fc = Card(PX, _y, w, 68);
        var fi = new UiInput("按房间名 / 房间号筛选…", 36, false, 120) { Location = new Point(20, 16), Size = new Size(320, 36), Value = _filter };
        fc.Controls.Add(fi);
        var fb = Btn("筛选", UiKind.Secondary, 36, "search", 76);
        fb.Location = new Point(352, 16);
        fb.Click += (_, _) => { _filter = fi.Value.Trim(); Rebuild(); };
        var rb = Btn("刷新大厅", UiKind.Primary, 36, "refresh", 120);
        rb.Location = new Point(352 + fb.Width + 8, 16);
        rb.Click += async (_, _) => await RefreshAsync();
        fc.Controls.Add(fb); fc.Controls.Add(rb);
        _y += 68 + 14;

        // 大厅列表
        var rooms = _lobby.Where(MatchesFilter).ToList();
        var lh = 56 + Math.Max(1, rooms.Count) * 72;
        var lc = Card(PX, _y, w, lh);
        lc.Controls.Add(new Label { Text = "联机大厅（公开房间 " + _lobby.Count + " 个" + (_filter.Length > 0 ? " · 筛选后 " + rooms.Count + " 个" : "") + "）", Font = Ui.F(11f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(20, 12), Size = new Size(w - 40, 24), UseMnemonic = false });
        if (rooms.Count == 0)
            lc.Controls.Add(new Label { Text = _loading ? "正在加载房间…" : (_lobby.Count == 0 ? "大厅暂时没有公开房间。去「创建房间」开一间吧！" : "没有符合筛选条件的房间。"), Font = Ui.F(9.2f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, 48), Size = new Size(w - 40, 22), UseMnemonic = false });
        var ly = 46;
        foreach (var r in rooms)
        {
            var rid = r.Str("id", "");
            var rname = r.Str("name", "?");
            var hasPwd = r.Bool("hasPassword");
            var cnt = r.Int("memberCount", 0); var maxp = r.Int("maxPlayers", 8);
            var full = cnt >= maxp;
            lc.Controls.Add(new Label { Text = rname, Font = Ui.F(10.2f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(20, ly + 6), Size = new Size(360, 22), UseMnemonic = false });
            lc.Controls.Add(new Label { Text = RoomMeta(r), Font = Ui.F(8.6f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, ly + 32), Size = new Size(w - 250, 20), UseMnemonic = false });
            var enter = Btn("详情", UiKind.Secondary, 32, "", 70);
            enter.Location = new Point(w - 236, ly + 12);
            enter.Click += (_, _) => OpenDetail(rid);
            var join = Btn(full ? "已满" : (hasPwd ? "输入密码加入" : "加入房间"), UiKind.Primary, 32, "", 0);
            join.Enabled = !full;
            join.Location = new Point(w - 160, ly + 12);
            var rc = r;
            join.Click += async (_, _) => await JoinAsync(rc);
            lc.Controls.Add(enter); lc.Controls.Add(join);
            ly += 72;
        }
        _y += lh + 14;
    }

    private bool MatchesFilter(JsonElement r)
    {
        if (_filter.Length == 0) return true;
        var f = _filter;
        return r.Str("name", "").Contains(f, StringComparison.OrdinalIgnoreCase) || r.Str("id", "").Contains(f, StringComparison.OrdinalIgnoreCase);
    }

    private static string OwnerText(JsonElement r)
    {
        var on = r.Str("ownerName", "?");
        var isOwner = r.Str("ownerId", "") == (App.User?.Id.ToString() ?? "");
        return isOwner ? "我" : "房主 " + on;
    }

    private static string RoomMeta(JsonElement r)
    {
        var s = "房主 " + r.Str("ownerName", "?") + " · " + r.Int("memberCount", 0) + "/" + r.Int("maxPlayers", 8);
        if (r.Bool("hasPassword")) s += " · 密码房";
        if (r.Bool("verifyOfficial")) s += " · 仅正版";
        if (r.Bool("tunnelEnabled")) s += " · P2P 中转已开启" + (r.Bool("tunnelOnline") ? "（在线）" : "（等待接入）");
        var addr = r.Str("gameAddress", "");
        if (addr.Length > 0) s += " · " + addr;
        return s;
    }

    // ------------------------------------------------------------------ 好友联机
    private void BuildFriends(int w)
    {
        var fc = Card(PX, _y, w, 68);
        fc.Controls.Add(new Label { Text = "好友联机（好友正在的联机房间）", Font = Ui.F(11f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(20, 22), Size = new Size(360, 24), UseMnemonic = false });
        var rb = Btn("刷新", UiKind.Secondary, 36, "refresh", 86);
        rb.Location = new Point(w - 106, 16);
        rb.Click += async (_, _) => await RefreshAsync();
        fc.Controls.Add(rb);
        _y += 68 + 14;

        var lh = 56 + Math.Max(1, _friends.Count) * 72;
        var lc = Card(PX, _y, w, lh);
        lc.Controls.Add(new Label { Text = "好友的房间（" + _friends.Count + "）", Font = Ui.F(11f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(20, 12), Size = new Size(300, 24), UseMnemonic = false });
        if (_friends.Count == 0)
            lc.Controls.Add(new Label { Text = "现在没有好友开着联机房间。加好友后，好友在大厅或好友房里的房间会出现在这里，可直接加入。", Font = Ui.F(9.2f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, 48), Size = new Size(w - 40, 22), UseMnemonic = false });
        var ly = 46;
        foreach (var r in _friends)
        {
            var rid = r.Str("id", "");
            var rname = r.Str("name", "?");
            var hasPwd = r.Bool("hasPassword");
            var cnt = r.Int("memberCount", 0); var maxp = r.Int("maxPlayers", 8);
            var full = cnt >= maxp;
            var mine = _mine.Any(m => m.Str("id", "") == rid);
            lc.Controls.Add(new Label { Text = rname, Font = Ui.F(10.2f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(20, ly + 6), Size = new Size(360, 22), UseMnemonic = false });
            lc.Controls.Add(new Label { Text = RoomMeta(r), Font = Ui.F(8.6f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, ly + 32), Size = new Size(w - 250, 20), UseMnemonic = false });
            var enter = Btn("详情", UiKind.Secondary, 32, "", 70);
            enter.Location = new Point(w - 236, ly + 12);
            enter.Click += (_, _) => OpenDetail(rid);
            var join = Btn(mine ? "已加入" : (full ? "已满" : (hasPwd ? "输入密码加入" : "加入房间")), mine ? UiKind.Secondary : UiKind.Primary, 32, "", 0);
            join.Enabled = !mine && !full;
            join.Location = new Point(w - 160, ly + 12);
            var rc = r;
            join.Click += async (_, _) => await JoinAsync(rc);
            lc.Controls.Add(enter); lc.Controls.Add(join);
            ly += 72;
        }
        _y += lh + 14;
    }

    // ------------------------------------------------------------------ 创建房间
    private void BuildCreate(int w)
    {
        var cw = Math.Min(760, w);
        var c = Card(PX, _y, cw, 420);
        c.Controls.Add(new Label { Text = "创建房间", Font = Ui.F(11.2f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(20, 14), Size = new Size(300, 24), UseMnemonic = false });

        c.Controls.Add(new Label { Text = "房间名（2~32 字符）", Font = Ui.F(8.8f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, 46), Size = new Size(300, 18), UseMnemonic = false });
        var nameIn = new UiInput("例如：周末生存服", 36, false, 32) { Location = new Point(20, 66), Size = new Size(380, 36) };
        c.Controls.Add(nameIn);

        c.Controls.Add(new Label { Text = "加入方式", Font = Ui.F(8.8f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(420, 46), Size = new Size(200, 18), UseMnemonic = false });
        var modePub = Btn("公开（无需密码）", _cMode == "public" ? UiKind.Primary : UiKind.Secondary, 34, "", 0);
        modePub.Location = new Point(420, 67);
        var modePwd = Btn("密码房", _cMode == "password" ? UiKind.Primary : UiKind.Secondary, 34, "", 0);
        modePwd.Location = new Point(420 + modePub.Width + 8, 67);
        modePub.Click += (_, _) => { _cMode = "public"; Rebuild(); };
        modePwd.Click += (_, _) => { _cMode = "password"; Rebuild(); };
        c.Controls.Add(modePub); c.Controls.Add(modePwd);

        c.Controls.Add(new Label { Text = _cMode == "password" ? "房间密码（4~32 位）" : "房间密码（选择「密码房」后填写）", Font = Ui.F(8.8f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, 114), Size = new Size(360, 18), UseMnemonic = false });
        var pwdIn = new UiInput("密码（4~32 位）", 36, true, 32) { Location = new Point(20, 134), Size = new Size(380, 36), Enabled = _cMode == "password" };
        c.Controls.Add(pwdIn);

        c.Controls.Add(new Label { Text = "最大人数（2~32；普通 8 人，Support 可设更多）", Font = Ui.F(8.8f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(420, 114), Size = new Size(320, 18), UseMnemonic = false });
        var maxIn = new UiInput("最大人数", 36, false, 3) { Location = new Point(420, 134), Size = new Size(150, 36), Value = Math.Max(2, Math.Min(32, App.Store.Settings.RoomDefaultMaxPlayers)).ToString() };
        c.Controls.Add(maxIn);

        c.Controls.Add(new Label { Text = "游戏版本（可选）", Font = Ui.F(8.8f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, 182), Size = new Size(300, 18), UseMnemonic = false });
        var vx = 20; var vy = 204;
        var versions = App.InstalledVersions.Take(8).ToList();
        if (versions.Count == 0) versions.Add("未检测到已安装版本");
        if (_cVersion.Length == 0 || !versions.Contains(_cVersion)) _cVersion = versions[0];
        foreach (var v in versions)
        {
            var ver = v;
            var vb = Btn(v, _cVersion == v ? UiKind.Primary : UiKind.Secondary, 32, "", 0);
            if (vx + vb.Width > cw - 20) { vx = 20; vy += 38; }
            vb.Location = new Point(vx, vy);
            vb.Click += (_, _) => { _cVersion = ver; Rebuild(); };
            c.Controls.Add(vb);
            vx += vb.Width + 8;
        }

        var worldY = vy + 46;
        c.Controls.Add(new Label { Text = "世界 / 存档名（可选）", Font = Ui.F(8.8f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, worldY), Size = new Size(300, 18), UseMnemonic = false });
        var worldIn = new UiInput("例如：世界 / world（可选）", 36, false, 40) { Location = new Point(20, worldY + 20), Size = new Size(380, 36) };
        c.Controls.Add(worldIn);
        c.Controls.Add(new Label { Text = "游戏地址 / 端口（可选）", Font = Ui.F(8.8f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(420, worldY), Size = new Size(300, 18), UseMnemonic = false });
        var addrIn = new UiInput("例如 127.0.0.1:25565（可留空）", 36, false, 60) { Location = new Point(420, worldY + 20), Size = new Size(300, 36) };
        c.Controls.Add(addrIn);

        var oy = worldY + 70;
        var official = new UiToggle(_cOfficial) { Location = new Point(20, oy) };
        official.CheckedChanged += (_, _) => _cOfficial = official.Checked;
        c.Controls.Add(official);
        c.Controls.Add(new Label { Text = "仅允许正版（微软登录）玩家加入（友好限制）", Font = Ui.F(9.2f), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(52, oy + 4), Size = new Size(380, 22), UseMnemonic = false });

        var by = oy + 48;
        var create = Btn("创建房间", UiKind.Primary, 38, "add", 132);
        create.Location = new Point(20, by);
        create.Click += async (_, _) =>
        {
            var name = nameIn.Value.Trim();
            if (name.Length < 1 || name.Length > 32) { Toast("房间名长度需为 1~32 个字符。", "error"); return; }
            int mp;
            if (!int.TryParse(maxIn.Value.Trim(), out mp)) mp = 8;
            mp = Math.Clamp(mp, 2, 32);
            var pwd = pwdIn.Value.Trim();
            if (_cMode == "password" && (pwd.Length < 4 || pwd.Length > 32)) { Toast("密码房需要 4~32 位密码。", "error"); return; }
            var addr = addrIn.Value.Trim();
            if (addr.Length == 0)
            {
                var world = worldIn.Value.Trim();
                addr = "版本 " + _cVersion + (world.Length > 0 ? " · 世界 " + world : "");
            }
            try
            {
                var res = await App.Api.SendAsync(HttpMethod.Post, "api/rooms", new { name, mode = _cMode == "password" ? "password" : "public", password = _cMode == "password" ? pwd : null, verifyOfficial = _cOfficial, maxPlayers = mp, gameAddress = addr, accountMode = "offline" });
                Toast("房间已创建：" + name, "success");
                var newId = res.Get("room") is { ValueKind: JsonValueKind.Object } rm ? rm.Str("id", "") : res.Str("id", "");
                await RefreshAsync();
                if (newId.Length > 0 && Guid.TryParse(newId, out _)) { _detail = res; _detailId = newId; _detailError = ""; }
                if (Visible) Rebuild();
            }
            catch (ApiException ex) { Toast(ex.Message, "error"); }
            catch (Exception ex) { Toast("创建失败：" + ex.Message, "error"); }
        };
        var hint = new Label { Text = "提示：创建成功后进入房间详情，可在「P2P 中转」里把中转地址分享给朋友；没有公网 IP 也能一起玩。", Font = Ui.F(8.6f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(160, by + 10), Size = new Size(cw - 180, 20), UseMnemonic = false };
        c.Controls.Add(create); c.Controls.Add(hint);
        _y += 420 + 14;
    }

    // ------------------------------------------------------------------ 本地联机
    private void BuildLocal(int w)
    {
        var c = Card(PX, _y, w, 236);
        c.Controls.Add(new Label { Text = "本地联机（局域网）", Font = Ui.F(11.2f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(20, 14), Size = new Size(300, 24), UseMnemonic = false });
        c.Controls.Add(new Label { Text = "同一局域网 / 同一 Wi-Fi 下的朋友可以直接连你的电脑，无需大厅房间。", Font = Ui.F(9f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, 42), Size = new Size(w - 40, 20), UseMnemonic = false });
        var ips = LocalIps();
        if (ips.Count == 0) ips.Add("（未检测到局域网地址）");
        var ly = 76;
        foreach (var ip in ips.Take(4))
        {
            c.Controls.Add(new Label { Text = "本机局域网地址：" + ip + "    游戏端口：25565（Minecraft 默认）", Font = Ui.F(9.6f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(20, ly), Size = new Size(w - 200, 22), UseMnemonic = false });
            var ipc = ip;
            var cp = Btn("复制地址", UiKind.Secondary, 30, "copy", 100);
            cp.Location = new Point(w - 140, ly - 4);
            cp.Click += (_, _) => { try { Clipboard.SetText(ipc + ":25565"); Toast("已复制：" + ipc + ":25565", "success"); } catch { } };
            c.Controls.Add(cp);
            ly += 30;
        }
        c.Controls.Add(new Label { Text = "怎么用：① 在「创建房间」开一个房间（可开启 P2P 中转，让别人无需端口映射也能进）② 在游戏里对局域网世界「对局域网开放」③ 朋友在多人游戏里输入上方的地址，或在「联机大厅」加入你的房间。", Font = Ui.F(8.8f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, ly + 6), Size = new Size(w - 40, 40), UseMnemonic = false });
        c.Controls.Add(new Label { Text = "说明：本地联机显示的是本机网卡地址；跨网络联机请用「联机大厅 / 好友联机」+ P2P 中转。", Font = Ui.F(8.6f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, ly + 54), Size = new Size(w - 40, 20), UseMnemonic = false });
        _y += 236 + 14;
    }

    private static List<string> LocalIps()
    {
        var list = new List<string>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    var s = ua.Address.ToString();
                    if (s.StartsWith("169.254.") || s.StartsWith("127.")) continue;
                    if (!list.Contains(s)) list.Add(s);
                }
            }
        }
        catch { }
        return list;
    }

    // ------------------------------------------------------------------ 联机设置
    private void BuildSettings(int w)
    {
        var c = Card(PX, _y, w, 348);
        c.Controls.Add(new Label { Text = "联机设置（创建房间的默认值）", Font = Ui.F(11.2f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(20, 14), Size = new Size(420, 24), UseMnemonic = false });

        var official = new UiToggle(App.Store.Settings.RoomDefaultVerifyOfficial) { Location = new Point(20, 56) };
        official.CheckedChanged += (_, _) => App.SetSetting(s => s.RoomDefaultVerifyOfficial = official.Checked);
        c.Controls.Add(official);
        c.Controls.Add(new Label { Text = "创建房间默认「仅允许正版玩家加入」", Font = Ui.F(9.4f), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(52, 60), Size = new Size(420, 22), UseMnemonic = false });

        var tunnel = new UiToggle(App.Store.Settings.RoomDefaultTunnel) { Location = new Point(20, 100) };
        tunnel.CheckedChanged += (_, _) => App.SetSetting(s => s.RoomDefaultTunnel = tunnel.Checked);
        c.Controls.Add(tunnel);
        c.Controls.Add(new Label { Text = "创建房间默认允许 P2P 中转（开启后你的设备会帮别人转发联机数据，可在房间详情里随时关闭）", Font = Ui.F(9.4f), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(52, 104), Size = new Size(w - 80, 22), UseMnemonic = false });

        var auto = new UiToggle(App.Store.Settings.RoomAutoAcceptFriends) { Location = new Point(20, 144) };
        auto.CheckedChanged += (_, _) => App.SetSetting(s => s.RoomAutoAcceptFriends = auto.Checked);
        c.Controls.Add(auto);
        c.Controls.Add(new Label { Text = "开启局域网联机（游戏内「对局域网开放」的默认端口 25565）", Font = Ui.F(9.4f), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(52, 148), Size = new Size(w - 80, 22), UseMnemonic = false });

        c.Controls.Add(new Label { Text = "默认最大人数（2~32）", Font = Ui.F(8.8f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, 190), Size = new Size(240, 18), UseMnemonic = false });
        var maxIn = new UiInput("最大人数", 36, false, 3) { Location = new Point(20, 210), Size = new Size(150, 36), Value = App.Store.Settings.RoomDefaultMaxPlayers.ToString() };
        c.Controls.Add(maxIn);
        var save = Btn("保存", UiKind.Primary, 36, "save", 92);
        save.Location = new Point(180, 210);
        save.Click += (_, _) =>
        {
            if (!int.TryParse(maxIn.Value.Trim(), out var mp) || mp < 2 || mp > 32) { Toast("默认最大人数需为 2~32。", "error"); return; }
            App.SetSetting(s => s.RoomDefaultMaxPlayers = mp);
            Toast("联机设置已保存。", "success");
        };
        c.Controls.Add(save);

        c.Controls.Add(new Label { Text = "关于 P2P 中转：房主在房间详情里开启后，会生成「中转地址 host:port」与「本地加入端口」；朋友用「通过中转加入」即可经 MChub 中转服务器连到房主的游戏端口（默认 25565）。数据经中转加密转发；房主可在房间详情里随时关闭。", Font = Ui.F(8.6f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, 262), Size = new Size(w - 40, 60), UseMnemonic = false });
        _y += 348 + 14;
    }

    // ------------------------------------------------------------------ 房间详情
    private void BuildDetail(int w)
    {
        var back = Btn("← 返回列表", UiKind.Secondary, 34, "", 110);
        back.Location = new Point(PX, _y);
        back.Click += (_, _) => CloseDetail();
        Controls.Add(back);
        var rb = Btn("刷新", UiKind.Secondary, 34, "refresh", 86);
        rb.Location = new Point(PX + back.Width + 8, _y);
        rb.Click += async (_, _) => await LoadDetailAsync(_detailId);
        Controls.Add(rb);
        _y += 46;

        if (_detail is not { ValueKind: JsonValueKind.Object } || _detail.Value.Get("room") is not { ValueKind: JsonValueKind.Object })
        {
            var c = Card(PX, _y, w, 96);
            c.Paint += (_, e) => { var p = ThemeManager.Pal; var g = e.Graphics; Ui.Text(g, _loadingDetail ? "正在加载房间…" : ("加载房间失败：" + (_detailError.Length > 0 ? _detailError : "房间不存在")), Ui.F(9.6f), _loadingDetail ? p.Muted : p.Danger, new RectangleF(20, 36, c.Width - 40, 24)); };
            _y += 96 + 14;
            return;
        }

        var room = _detail.Value.Get("room")!.Value;
        var members = _detail.Value.Arr("members");
        var rid = room.Str("id", _detailId);
        var rname = room.Str("name", "?");
        var isOwner = room.Str("ownerId", "") == (App.User?.Id.ToString() ?? "");
        var isMember = members.Any(m => m.Str("userId", "") == (App.User?.Id.ToString() ?? ""));
        var tunnelEnabled = room.Bool("tunnelEnabled");
        var tunnelOnline = room.Bool("tunnelOnline");
        var tHost = room.Str("tunnelHost", ""); var tPort = room.Int("tunnelPort", 0); var tLocal = room.Int("tunnelLocalPort", 0); var lanPort = room.Int("lanPort", 25565);
        var hostActive = TunnelClient.HostActive && _tunnelRoom == rid;
        var joinActive = TunnelClient.JoinActive && _tunnelRoom == rid;

        // 房间信息卡
        var cc = Card(PX, _y, w, 206);
        cc.Paint += (_, e) =>
        {
            var p = ThemeManager.Pal; var g = e.Graphics; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            Ui.Text(g, rname, Ui.F(16f, true), p.Text, new RectangleF(24, 18, w - 48, 32));
            var cx = 24f; var cf = Ui.F(8.6f, true);
            void Chip(string text, Color fg, Color bg)
            {
                var sz = g.MeasureString(text, cf);
                var rr = new RectangleF(cx, 56, sz.Width + 18, 24);
                Ui.FillRound(g, rr, bg, 12);
                Ui.Text(g, text, cf, fg, rr, StringAlignment.Center);
                cx += rr.Width + 8;
            }
            Chip(room.Str("mode", "public") switch { "public" => "公开", "password" => "密码房", "friend" => "好友房", _ => "房间" }, p.Accent, p.AccentSoft);
            Chip(room.Int("memberCount", 0) + " / " + room.Int("maxPlayers", 8) + " 人", p.Text, p.CardAlt);
            if (room.Bool("verifyOfficial")) Chip("仅正版", p.Text, p.CardAlt);
            if (tunnelEnabled) Chip(tunnelOnline ? "P2P 中转 · 在线" : "P2P 中转 · 等待接入", Color.FromArgb(60, 170, 120), Color.FromArgb(30, 60, 190, 130));
            if (isOwner) Chip("我是房主", p.Muted, p.CardAlt); else if (isMember) Chip("已加入", p.Muted, p.CardAlt);
            Ui.Text(g, "房主：" + room.Str("ownerName", "?") + "    创建时间：" + room.Str("createdAt", "").Replace("T", " ").Split('.')[0] + "    房间号：" + rid, Ui.F(8.8f), p.Muted, new RectangleF(24, 90, w - 48, 20));
            var addr = room.Str("gameAddress", "");
            Ui.Text(g, "游戏地址 / 信息：" + (addr.Length > 0 ? addr : "（房主未填写，离线联机请用 P2P 中转或自建局域网）"), Ui.F(9.4f), p.Text, new RectangleF(24, 116, w - 48, 22));
            Ui.Text(g, "把房间号或本页地址告诉朋友；也可让朋友在「联机大厅」搜索房间名直接加入。", Ui.F(8.6f), p.Faint, new RectangleF(24, 140, w - 48, 20));
            Ui.Text(g, "P2P 中转地址：" + (tunnelEnabled ? tHost + ":" + tPort : "未开启") + (tunnelEnabled && tLocal > 0 ? "    本地加入端口：" + tLocal : "") + "    房主游戏端口：" + lanPort, Ui.F(8.8f), tunnelEnabled ? p.Text : p.Faint, new RectangleF(24, 166, w - 48, 20));
        };
        _y += 206 + 12;

        // 操作按钮：复制房间号 / 复制地址 / 离开或关闭
        var bx = PX;
        var cpId = Btn("复制房间号", UiKind.Secondary, 34, "copy", 110);
        cpId.Location = new Point(bx, _y); bx += cpId.Width + 8;
        cpId.Click += (_, _) => { try { Clipboard.SetText(rid); Toast("已复制房间号。", "success"); } catch { } };
        Controls.Add(cpId);
        var addrTxt = room.Str("gameAddress", "");
        if (addrTxt.Length > 0)
        {
            var cpAddr = Btn("复制游戏地址", UiKind.Secondary, 34, "copy", 120);
            cpAddr.Location = new Point(bx, _y); bx += cpAddr.Width + 8;
            cpAddr.Click += (_, _) => { try { Clipboard.SetText(addrTxt); Toast("已复制：" + addrTxt, "success"); } catch { } };
            Controls.Add(cpAddr);
        }
        if (isMember)
        {
            var leave = Btn(isOwner ? "关闭房间" : "离开房间", UiKind.Ghost, 34, "", 100);
            leave.Location = new Point(bx, _y); bx += leave.Width + 8;
            leave.Click += async (_, _) =>
            {
                if (isOwner) { if (!Host.Confirm("关闭房间", "关闭后所有成员都会被移出房间，确定关闭「" + rname + "」吗？", "关闭房间", true)) return; }
                else if (!Host.Confirm("离开房间", "确定离开「" + rname + "」吗？", "离开", false)) return;
                try
                {
                    await App.Api.SendAsync(HttpMethod.Post, "api/rooms/" + Uri.EscapeDataString(rid) + (isOwner ? "/close" : "/leave"), new { });
                    TunnelClient.StopAll(); _tunnelMsg = "";
                    Toast(isOwner ? "房间已关闭。" : "已离开房间。", "success");
                    _detailId = ""; _detail = null;
                    await RefreshAsync();
                    if (Visible) Rebuild();
                }
                catch (ApiException ex) { Toast(ex.Message, "error"); }
                catch (Exception ex) { Toast("操作失败：" + ex.Message, "error"); }
            };
            Controls.Add(leave);
        }
        else if (!isMember)
        {
            var joinB = Btn("加入房间", UiKind.Primary, 34, "", 100);
            joinB.Location = new Point(bx, _y); bx += joinB.Width + 8;
            joinB.Click += async (_, _) => await JoinAsync(room);
            Controls.Add(joinB);
        }
        _y += 34 + 14;

        // P2P 中转卡
        var tc = Card(PX, _y, w, isOwner ? 196 : 156);
        tc.Controls.Add(new Label { Text = "P2P 中转（服务器中转联机）", Font = Ui.F(10.6f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(20, 12), Size = new Size(340, 24), UseMnemonic = false });
        if (isOwner)
        {
            tc.Controls.Add(new Label { Text = "开启后：你的游戏需要先「对局域网开放」（端口默认 25565），服务器会生成中转地址给朋友；朋友用「通过中转加入」或直接连接 127.0.0.1:本地加入端口。", Font = Ui.F(8.6f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, 40), Size = new Size(w - 40, 36), UseMnemonic = false });
            tc.Controls.Add(new Label { Text = "房主游戏端口（LAN 端口）", Font = Ui.F(8.6f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, 84), Size = new Size(200, 18), UseMnemonic = false });
            var portIn = new UiInput("25565", 34, false, 5) { Location = new Point(20, 104), Size = new Size(110, 34), Value = lanPort.ToString() };
            tc.Controls.Add(portIn);
            var startB = Btn(hostActive ? "重启 P2P 中转" : "开启 P2P 中转", UiKind.Primary, 34, "server", 150);
            startB.Location = new Point(144, 104);
            startB.Click += async (_, _) =>
            {
                if (!int.TryParse(portIn.Value.Trim(), out var lp) || lp < 1 || lp > 65535) { Toast("游戏端口需为 1~65535。", "error"); return; }
                try
                {
                    TunnelClient.StopHost();
                    var res = await App.Api.SendAsync(HttpMethod.Post, "api/rooms/" + Uri.EscapeDataString(rid) + "/tunnel/start", new { lanPort = lp }, timeoutMs: 10000);
                    var host = res.Str("host", ""); var port = res.Int("port", 0); var secret = res.Str("secret", "");
                    var ok = await TunnelClient.StartHostAsync(rid, host, port, secret, lp);
                    if (!ok) { Toast("P2P 中转启动失败：" + (TunnelClient.LastError ?? "未知错误"), "error"); try { await App.Api.SendAsync(HttpMethod.Post, "api/rooms/" + Uri.EscapeDataString(rid) + "/tunnel/stop", new { }); } catch { } }
                    else { _tunnelRoom = rid; _tunnelMsg = "P2P 中转已开启：朋友可用中转地址加入。"; Toast("P2P 中转已开启：" + host + ":" + port, "success"); }
                    await LoadDetailAsync(rid);
                }
                catch (ApiException ex) { Toast(ex.Message, "error"); }
                catch (Exception ex) { Toast("开启失败：" + ex.Message, "error"); }
            };
            tc.Controls.Add(startB);
            if (tunnelEnabled)
            {
                var stopB = Btn("关闭 P2P 中转", UiKind.Ghost, 34, "", 130);
                stopB.Location = new Point(144 + startB.Width + 8, 104);
                stopB.Click += async (_, _) =>
                {
                    try
                    {
                        await App.Api.SendAsync(HttpMethod.Post, "api/rooms/" + Uri.EscapeDataString(rid) + "/tunnel/stop", new { });
                        TunnelClient.StopHost(); if (_tunnelRoom == rid) _tunnelMsg = "";
                        Toast("P2P 中转已关闭。", "success");
                        await LoadDetailAsync(rid);
                    }
                    catch (Exception ex) { Toast("关闭失败：" + ex.Message, "error"); }
                };
                tc.Controls.Add(stopB);
            }
            var stateTxt = tunnelEnabled ? (tunnelOnline ? "● 中转在线：已有加入者通过你中转" : "○ 中转已开启，等待加入者") : "○ 中转未开启";
            tc.Controls.Add(new Label { Text = "状态：" + stateTxt + (_tunnelMsg.Length > 0 ? "    " + _tunnelMsg : ""), Font = Ui.F(8.8f), ForeColor = tunnelEnabled && tunnelOnline ? SuccessC : Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, 154), Size = new Size(w - 40, 20), UseMnemonic = false });
        }
        else
        {
            tc.Controls.Add(new Label { Text = tunnelEnabled ? ("房主已开启 P2P 中转，可经中转直接加入：中转地址 " + tHost + ":" + tPort + "，本地加入端口 " + tLocal + "。") : "房主还没有开启 P2P 中转。若无法直连，请让房主在详情里开启后刷新本页。", Font = Ui.F(8.8f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, 42), Size = new Size(w - 40, 36), UseMnemonic = false });
            if (tunnelEnabled)
            {
                var jb = Btn(joinActive ? "本地隧道已开启（重启）" : "通过中转加入（本机隧道）", UiKind.Primary, 34, "server", 200);
                jb.Location = new Point(20, 88);
                jb.Click += (_, _) =>
                {
                    var ok = TunnelClient.StartJoin(rid, tHost, tPort, tLocal, out var err);
                    if (ok) { _tunnelRoom = rid; _tunnelMsg = "本地隧道已开启"; Toast("本地隧道已开启：在 Minecraft 多人游戏里连接 127.0.0.1:" + tLocal, "success"); }
                    else Toast("启动本地隧道失败：" + err, "error");
                    Rebuild();
                };
                tc.Controls.Add(jb);
                var jl = new Label { Text = (joinActive ? "● 本机隧道运行中：" : "○ ") + "连接 127.0.0.1:" + tLocal + " 即经由中转访问房主的游戏端口。", Font = Ui.F(8.8f), ForeColor = joinActive ? SuccessC : Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, 128), Size = new Size(w - 40, 20), UseMnemonic = false };
                tc.Controls.Add(jl);
            }
        }
        _y += (isOwner ? 196 : 156) + 14;

        // 成员列表
        var mh = 56 + Math.Max(1, members.Count) * 40;
        var mc = Card(PX, _y, w, mh);
        mc.Controls.Add(new Label { Text = "房间成员（" + members.Count + "）", Font = Ui.F(10.6f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(20, 12), Size = new Size(300, 24), UseMnemonic = false });
        if (members.Count == 0) mc.Controls.Add(new Label { Text = "还没有成员。", Font = Ui.F(9f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, 44), Size = new Size(300, 22), UseMnemonic = false });
        var my2 = 46;
        foreach (var m in members)
        {
            var isOwn = m.Str("userId", "") == room.Str("ownerId", "");
            var on = m.Bool("online");
            mc.Controls.Add(new Label { Text = m.Str("username", "?") + (isOwn ? "  ·  房主" : "") + "  ·  Lv." + m.Int("level", 1) + "  ·  " + (on ? "● 在线" : "○ 离线") + "  ·  " + (m.Str("accountMode", "offline") == "offline" ? "离线账号" : "正版账号"), Font = Ui.F(9.2f), ForeColor = on ? TextC : Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, my2), Size = new Size(w - 40, 22), UseMnemonic = false });
            my2 += 40;
        }
        _y += mh + 14;
    }
}
