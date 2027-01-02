using System.Text.Json;

namespace MChub.App.Pages;

/// <summary>社交（原生）：好友与私聊 + 群组（交友广场大群、公开群、私密群、群聊、成员管理）。</summary>
public sealed class FriendsPage : PageBase
{
    private List<JsonElement> _friends = new();
    private List<JsonElement> _requests = new();
    private List<JsonElement> _messages = new();
    private string _selectedId = "";
    private bool _loaded, _loading;
    private string _error = "";
    private bool _msgLoading;
    private string _tab = "friends"; // friends | groups
    private List<JsonElement> _groups = new();
    private bool _groupsLoaded, _groupsLoading;
    private string _groupsError = "";
    private string _groupView = "mine"; // mine | discover | create
    private string _groupId = "";
    private JsonElement? _groupDetail;
    private List<JsonElement> _groupMembers = new();
    private List<JsonElement> _groupMessages = new();
    private string _groupMsgDraft = "";
    private string _gName = "", _gDesc = "";
    private bool _gPublic = true;
    private readonly bool _hub;

    public FriendsPage(IPageHost host, bool hub = false) : base(host) { _hub = hub; }

    public override void OnShow(object? arg)
    {
        if (_hub)
        {
            _tab = "groups"; _groupView = "mine"; _groupDetail = null; _groupId = ""; _groupsLoaded = false;
            Rebuild();
            _ = OpenHubAsync();
            return;
        }
        if (arg is string s)
        {
            if (s == "groups" || s == "plaza") { _tab = "groups"; }
            else if (s == "friends") { _tab = "friends"; }
            else { _tab = "friends"; _selectedId = s; }
        }
        Rebuild();
        if (_tab == "groups") _ = RefreshGroupsAsync(); else _ = RefreshAllAsync();
    }

    private async Task RefreshAllAsync()
    {
        if (App.User is null) return;
        _loading = true;
        try
        {
            var fr = await App.Api.SendAsync(HttpMethod.Get, "api/friends");
            _friends = fr.ValueKind == JsonValueKind.Array ? fr.EnumerateArray().Select(x => x.Clone()).ToList() : new();
            var rq = await App.Api.SendAsync(HttpMethod.Get, "api/friends/requests");
            _requests = rq.ValueKind == JsonValueKind.Array ? rq.EnumerateArray().Select(x => x.Clone()).ToList() : new();
            _loaded = true; _error = "";
            if (_selectedId.Length == 0 && _friends.Count > 0) _selectedId = _friends[0].Str("id", _friends[0].Str("userId", ""));
        }
        catch (ApiException ex) { _error = ex.Message; _loaded = true; }
        catch (Exception ex) { _error = "加载失败：" + ex.Message; _loaded = true; }
        _loading = false;
        await LoadMessagesAsync(false);
        if (Visible) Rebuild();
    }

    private async Task LoadMessagesAsync(bool rebuild)
    {
        if (App.User is null || _selectedId.Length == 0) { _messages = new(); if (rebuild && Visible) Rebuild(); return; }
        _msgLoading = true;
        try
        {
            var res = await App.Api.SendAsync(HttpMethod.Get, "api/messages/" + Uri.EscapeDataString(_selectedId) + "?limit=50");
            _messages = res.ValueKind == JsonValueKind.Array ? res.EnumerateArray().Select(x => x.Clone()).ToList() : new();
        }
        catch { _messages = new(); }
        _msgLoading = false;
        if (rebuild && Visible) Rebuild();
    }

    private string CurrentName => App.User?.Username ?? "";

    protected override void Build()
    {
        var w = PW;
        _y = Head("MCHUB · 社交", "社交与群组", "好友私聊、群组聊天、交友广场大群都在这里。") + 2;

        // 顶部页签：好友与私聊 / 群组
        int tabX = PX;
        var tabFriends = Btn("好友与私聊", _tab == "friends" ? UiKind.Primary : UiKind.Secondary, 36, "people");
        Add(tabFriends, tabX, _y, tabFriends.Width, 36);
        tabX += tabFriends.Width + 8;
        tabFriends.Click += (_, _) => { _tab = "friends"; Rebuild(); _ = RefreshAllAsync(); };
        var tabGroups = Btn("群组" + (_tab == "groups" ? "" : ""), _tab == "groups" ? UiKind.Primary : UiKind.Secondary, 36, "chat");
        Add(tabGroups, tabX, _y, tabGroups.Width, 36);
        tabGroups.Click += (_, _) => { _tab = "groups"; _groupDetail = null; _groupId = ""; _groupView = "mine"; Rebuild(); _ = RefreshGroupsAsync(); };
        _y += 36 + 12;

        if (App.User is null)
        {
            var c = Card(PX, _y, w, 170);
            c.Paint += (_, e) => { var p = ThemeManager.Pal; var g = e.Graphics; Ui.Text(g, "登录后添加好友、私聊", Ui.F(14f, true), p.Text, new RectangleF(0, 36, c.Width, 30), StringAlignment.Center); Ui.Text(g, "好友功能需要 MChub 账号。", Ui.F(9.4f), p.Muted, new RectangleF(0, 70, c.Width, 24), StringAlignment.Center); };
            var b = Btn("登录 / 注册", UiKind.Primary, 38, "lock", 130);
            b.Location = new Point(w / 2 + PX - 65, _y + 106);
            b.Click += (_, _) => Host.ShowLogin();
            Controls.Add(b);
            b.BringToFront();
            _y += 170 + 20; SetContentHeight(_y); return;
        }

        if (_tab == "groups") { BuildGroups(); return; }

        if (_error.Length > 0)
            Lbl("加载好友失败：" + _error, 9.6f, false, DangerC, PX, _y, w, 24);

        // 添加好友
        var add = Card(PX, _y, w, 70);
        var addIn = new UiInput("对方用户名，例如 Player123", 36, false, 260) { Location = new Point(16, 17), Size = new Size(280, 36) };
        var addBtn = Btn("发送好友请求", UiKind.Primary, 36, "add");
        addBtn.Location = new Point(304, 17);
        addBtn.Click += async (_, _) =>
        {
            var name = addIn.Value.Trim();
            if (name.Length == 0) { Toast("请输入对方用户名。", "error"); return; }
            try
            {
                await App.Api.SendAsync(HttpMethod.Post, "api/friends/requests", new { username = name });
                addIn.Value = ""; Toast("好友请求已发送。", "success");
                await RefreshAllAsync();
            }
            catch (ApiException ex) { Toast(ex.Message, "error"); }
            catch (Exception ex) { Toast("发送失败：" + ex.Message, "error"); }
        };
        var refBtn = Btn("刷新", UiKind.Secondary, 36, "refresh");
        refBtn.Location = new Point(304 + addBtn.Width + 8, 17);
        refBtn.Click += async (_, _) => await RefreshAllAsync();
        add.Controls.Add(addIn); add.Controls.Add(addBtn); add.Controls.Add(refBtn);
        _y += 70 + 12;

        // 好友请求
        if (_requests.Count > 0)
        {
            int rh = 36 + _requests.Count * 42 + 8;
            var rc = Card(PX, _y, w, rh);
            rc.Controls.Add(new Label { Text = "待处理的好友请求（" + _requests.Count + "）", Font = Ui.F(9.6f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(18, 10), Size = new Size(300, 22), UseMnemonic = false });
            int ry = 34;
            foreach (var r in _requests)
            {
                var rid = r.Str("id", "");
                var fromName = r.Str("fromUsername", r.Str("username", "?"));
                rc.Controls.Add(new Label { Text = fromName + " 请求加你为好友", Font = Ui.F(9.6f), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(18, ry + 11), Size = new Size(260, 22), UseMnemonic = false });
                var ok = Btn("接受", UiKind.Primary, 28, "check", 64);
                ok.Location = new Point(300, ry + 8);
                ok.Click += async (_, _) =>
                {
                    try { await App.Api.SendAsync(HttpMethod.Post, "api/friends/requests/" + Uri.EscapeDataString(rid) + "/accept", new { }); Toast("已接受好友请求。", "success"); await RefreshAllAsync(); }
                    catch (ApiException ex) { Toast(ex.Message, "error"); }
                };
                var no = Btn("忽略", UiKind.Ghost, 28, "", 56);
                no.Location = new Point(300 + ok.Width + 8, ry + 8);
                no.Click += async (_, _) =>
                {
                    try { await App.Api.SendAsync(HttpMethod.Delete, "api/friends/requests/" + Uri.EscapeDataString(rid)); Toast("已忽略。", "info"); await RefreshAllAsync(); }
                    catch (ApiException ex) { Toast(ex.Message, "error"); }
                };
                rc.Controls.Add(ok); rc.Controls.Add(no);
                ry += 42;
            }
            _y += rh + 12;
        }

        int leftW = Math.Min(340, Math.Max(240, w / 3));
        int rightX = PX + leftW + 14;
        int rightW = Math.Max(300, w - leftW - 14);

        // 好友列表
        int lh = 58 + Math.Max(1, _friends.Count) * 46 + 10;
        var lc = Card(PX, _y, leftW, lh);
        lc.Controls.Add(new Label { Text = "好友列表（" + _friends.Count + "）", Font = Ui.F(10f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(16, 12), Size = new Size(240, 24), UseMnemonic = false });
        if (_friends.Count == 0)
        {
            lc.Controls.Add(new Label { Text = "还没有好友，先添加一个吧。", Font = Ui.F(9.2f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(16, 50), Size = new Size(leftW - 32, 22), UseMnemonic = false });
        }
        int fy = 46;
        foreach (var f in _friends)
        {
            var fid = f.Str("id", f.Str("userId", ""));
            var fname = f.Str("username", "?");
            var remark = f.Str("remark", "");
            var show = remark.Length > 0 ? remark + "（" + fname + "）" : fname;
            var online = f.Bool("online");
            var lv = f.Int("level", 1);
            var sel = fid == _selectedId;
            var row = new Panel { BackColor = sel ? ThemeManager.Pal.AccentSoft : ThemeManager.Pal.CardAlt, Location = new Point(10, fy), Size = new Size(leftW - 20, 40) };
            row.Paint += (_, e) =>
            {
                var p = ThemeManager.Pal; var g = e.Graphics;
                var dot = online ? p.Success : p.Faint;
                using var b = new SolidBrush(dot); g.FillEllipse(b, 12, 16, 8, 8);
                Ui.Text(g, show, Ui.F(9.6f, sel), p.Text, new RectangleF(28, 2, row.Width - 96, 20));
                Ui.Text(g, "Lv." + lv + (online ? " · 在线" : " · 离线"), Ui.F(8.4f), p.Muted, new RectangleF(28, 20, row.Width - 96, 18));
            };
            var open = new UiIconBtn("chat", 26, "私聊") { Location = new Point(leftW - 20 - 64, 7) };
            open.Click += async (_, _) => { _selectedId = fid; Rebuild(); await LoadMessagesAsync(true); };
            row.Controls.Add(open);
            lc.Controls.Add(row);
            fy += 46;
        }
        _y += lh + 12;

        // 聊天区
        var cf = _friends.FirstOrDefault(x => x.Str("id", x.Str("userId", "")) == _selectedId);
        int chatH = 430;
        var cc = Card(rightX, _y, rightW, chatH);
        if (cf.ValueKind == JsonValueKind.Undefined)
        {
            cc.Paint += (_, e) => { var p = ThemeManager.Pal; Ui.Text(e.Graphics, "选择一位好友开始聊天", Ui.F(10f), p.Muted, new RectangleF(0, 0, cc.Width, cc.Height), StringAlignment.Center); };
        }
        else
        {
            var fid = _selectedId;
            var fname = cf.Str("username", "?");
            var remark = cf.Str("remark", "");
            var title = "与 " + (remark.Length > 0 ? remark : fname) + (remark.Length > 0 ? "（" + fname + "）" : "") + " 私聊";
            cc.Controls.Add(new Label { Text = title, Font = Ui.F(10f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(16, 10), Size = new Size(rightW - 32, 24), UseMnemonic = false });
            var transcript = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, BackColor = ThemeManager.Pal.CardAlt, ForeColor = ThemeManager.Pal.Text,
                Font = Ui.F(9.6f), Location = new Point(12, 42), Size = new Size(rightW - 24, chatH - 100), TabStop = false,
            };
            var sb = new System.Text.StringBuilder();
            foreach (var m in _messages)
            {
                var fromId = m.Str("fromUserId", "");
                var mine = fromId == App.User.Id.ToString();
                var who = mine ? "我" : (remark.Length > 0 ? remark : fname);
                var ts = DateTimeOffset.TryParse(m.Str("sentAt", ""), out var dt) ? dt.ToLocalTime().ToString("HH:mm") : "";
                sb.AppendLine("【" + who + "】 " + ts);
                sb.AppendLine(m.Str("text", ""));
                sb.AppendLine();
            }
            transcript.Text = sb.Length > 0 ? sb.ToString().TrimEnd() : "还没有消息，发送第一条吧。";
            transcript.SelectionStart = transcript.TextLength;
            transcript.ScrollToCaret();
            cc.Controls.Add(transcript);
            var msgIn = new UiInput("输入消息（1~2000 字）…", 36, false, 200) { Location = new Point(12, chatH - 48), Size = new Size(rightW - 200, 36) };
            var send = Btn("发送", UiKind.Primary, 36, "right");
            send.Location = new Point(rightW - send.Width - 12, chatH - 48);
            var refresh = new UiIconBtn("refresh", 30, "刷新消息") { Location = new Point(rightW - send.Width - 44, chatH - 45) };
            refresh.Click += async (_, _) => await LoadMessagesAsync(true);
            send.Click += async (_, _) =>
            {
                var text = msgIn.Value.Trim();
                if (text.Length == 0) return;
                try
                {
                    await App.Api.SendAsync(HttpMethod.Post, "api/messages/" + Uri.EscapeDataString(fid), new { text });
                    msgIn.Value = ""; await LoadMessagesAsync(true);
                }
                catch (ApiException ex) { Toast(ex.Message, "error"); }
                catch (Exception ex) { Toast("发送失败：" + ex.Message, "error"); }
            };
            cc.Controls.Add(msgIn); cc.Controls.Add(send); cc.Controls.Add(refresh);
        }
        _y += chatH + 14;
        SetContentHeight(_y);
    }

    // ======================= 群组（v8.0.0） =======================

    /// <summary>v9.3.0 A09：hub 广场直达交友广场大群（自动进入群详情）。</summary>
    private async Task OpenHubAsync()
    {
        try
        {
            await RefreshGroupsAsync();
            foreach (var g in _groups)
            {
                if (!g.Bool("isPlaza")) continue;
                var id = g.Str("id", "");
                if (id.Length == 0) continue;
                _groupView = "mine"; _groupId = id; _groupDetail = null;
                await LoadGroupDetailAsync(true);
                break;
            }
        }
        catch { }
    }

    private async Task RefreshGroupsAsync()
    {
        if (App.User is null) return;
        _groupsLoading = true; _groupsError = "";
        if (!_groupsLoaded) Rebuild();
        try
        {
            var res = await App.Api.SendAsync(HttpMethod.Get, "api/groups");
            _groups = res.Arr("items");
            _groupsLoaded = true;
            if (_groupId.Length > 0) await LoadGroupDetailAsync(false);
        }
        catch (ApiException ex) { _groupsError = ex.Message; _groupsLoaded = true; }
        catch (Exception ex) { _groupsError = "加载失败：" + ex.Message; _groupsLoaded = true; }
        _groupsLoading = false;
        if (Visible) Rebuild();
    }

    private async Task LoadGroupDetailAsync(bool rebuild)
    {
        if (_groupId.Length == 0) return;
        try
        {
            var res = await App.Api.SendAsync(HttpMethod.Get, "api/groups/" + Uri.EscapeDataString(_groupId));
            _groupDetail = res.Clone();
            _groupMembers = res.Arr("members");
            await LoadGroupMessagesAsync(false);
            try { await App.Api.SendAsync(HttpMethod.Post, "api/groups/" + Uri.EscapeDataString(_groupId) + "/read", new { }); } catch { }
        }
        catch (ApiException ex) { Toast(ex.Message, "error"); _groupDetail = null; _groupId = ""; }
        catch (Exception ex) { Toast("加载群组失败：" + ex.Message, "error"); _groupDetail = null; _groupId = ""; }
        if (rebuild && Visible) Rebuild();
    }

    private async Task LoadGroupMessagesAsync(bool rebuild)
    {
        if (_groupId.Length == 0) return;
        try
        {
            var r = await App.Api.SendAsync(HttpMethod.Get, "api/groups/" + Uri.EscapeDataString(_groupId) + "/messages");
            _groupMessages = r.Arr("items");
        }
        catch { _groupMessages = new(); }
        if (rebuild && Visible) Rebuild();
    }

    private void BuildGroups()
    {
        var w = PW;
        if (_groupDetail is not null) { BuildGroupDetail(); return; }

        int bx = PX;
        void ViewTab(string key, string label, string glyph)
        {
            var b = Btn(label, _groupView == key ? UiKind.Primary : UiKind.Secondary, 36, glyph);
            Add(b, bx, _y, b.Width, 36);
            bx += b.Width + 8;
            b.Click += (_, _) => { _groupView = key; Rebuild(); if (!_groupsLoaded) _ = RefreshGroupsAsync(); };
        }
        ViewTab("mine", "我的群组", "people");
        ViewTab("discover", "发现公开群", "globe");
        ViewTab("create", "创建群组", "add");
        var refresh = Btn("刷新", UiKind.Secondary, 36, "refresh");
        Add(refresh, bx, _y, refresh.Width, 36);
        refresh.Click += async (_, _) => { _groupsLoaded = false; await RefreshGroupsAsync(); };
        _y += 36 + 12;

        if (_groupsLoading && !_groupsLoaded) { Lbl("正在加载群组…", 10f, false, Muted, PX, _y + 4, w, 24); _y += 40; SetContentHeight(_y); return; }
        if (_groupsError.Length > 0)
        {
            var ec = Card(PX, _y, w, 100);
            ec.Paint += (_, e) => { var p = ThemeManager.Pal; Ui.Text(e.Graphics, "加载群组失败：" + _groupsError, Ui.F(10f), p.Danger, new RectangleF(20, 0, ec.Width - 40, ec.Height), StringAlignment.Center); };
            var retry = Btn("重试", UiKind.Secondary, 34, "refresh");
            Add(retry, PX + 20, _y + 72, retry.Width, 34);
            retry.Click += async (_, _) => { _groupsLoaded = false; await RefreshGroupsAsync(); };
            _y += 100 + 14; SetContentHeight(_y); return;
        }

        if (_groupView == "create") { BuildGroupCreate(); return; }

        var list = _groupView == "mine"
            ? _groups.Where(g => g.Bool("isPlaza") || g.Str("myRole", "").Length > 0).ToList()
            : _groups.Where(g => g.Bool("isPublic") && g.Str("myRole", "").Length == 0).ToList();

        if (list.Count == 0)
        {
            var c = Card(PX, _y, w, 84);
            var msg = _groupView == "mine" ? "你还没有加入任何群组。去「发现公开群」看看，或自己创建一个。" : "暂时没有可以加入的公开群，试着创建一个吧。";
            c.Paint += (_, e) => { var p = ThemeManager.Pal; Ui.Text(e.Graphics, msg, Ui.F(9.8f), p.Muted, new RectangleF(0, 0, c.Width, c.Height), StringAlignment.Center); };
            _y += 84 + 12;
        }

        foreach (var g in list)
        {
            var grp = g;
            var gid = grp.Str("id", "");
            var isMember = grp.Str("myRole", "").Length > 0 || grp.Bool("isPlaza");
            var gh = 104;
            var c = Card(PX, _y, w, gh);
            c.Paint += (_, e) =>
            {
                var p = ThemeManager.Pal; var g2 = e.Graphics;
                Ui.Text(g2, grp.Str("name", "群组"), Ui.F(12f, true), p.Text, new RectangleF(20, 12, w - 170, 24));
                float cx = 20;
                var cf = Ui.F(8.4f, true);
                void Chip(string text, Color fg, Color bg)
                {
                    var sz = g2.MeasureString(text, cf);
                    var r = new RectangleF(cx, 42, sz.Width + 16, 22);
                    Ui.FillRound(g2, r, bg, 11);
                    Ui.Text(g2, text, cf, fg, r, StringAlignment.Center);
                    cx += r.Width + 6;
                }
                if (grp.Bool("isPlaza")) Chip("交友广场 · 全员大群", p.Accent, p.AccentSoft);
                else Chip(grp.Bool("isPublic") ? "公开群" : "私密群", grp.Bool("isPublic") ? p.Success : p.Muted, grp.Bool("isPublic") ? Color.FromArgb(28, 180, 110, 60) : p.CardAlt);
                Chip("成员 " + grp.Int("memberCount", 0) + (grp.Int("maxMembers", 0) > 0 ? "/" + grp.Int("maxMembers", 0) : ""), p.Muted, p.CardAlt);
                if (grp.Int("unread", 0) > 0) Chip(grp.Int("unread", 0) + " 条未读", Color.White, p.Accent);
                var sub = grp.Str("description", "");
                if (sub.Length == 0) sub = "群主：" + grp.Str("ownerName", "");
                Ui.Text(g2, sub, Ui.F(9f), p.Muted, new RectangleF(20, 72, w - 170, 22));
                if (!isMember) Ui.Text(g2, "公开群 · 可直接加入", Ui.F(8.4f), p.Faint, new RectangleF(20, 92, 300, 16));
                else if (grp.Str("myRole", "") == "owner") Ui.Text(g2, "我是群主", Ui.F(8.4f), p.Faint, new RectangleF(20, 92, 300, 16));
            };
            var enter = Btn(isMember ? "进入" : "加入", isMember ? UiKind.Primary : UiKind.Secondary, 34, isMember ? "right" : "add");
            enter.Location = new Point(w - enter.Width - 18, 36);
            enter.Click += async (_, _) =>
            {
                if (!isMember)
                {
                    try { await App.Api.SendAsync(HttpMethod.Post, "api/groups/" + Uri.EscapeDataString(gid) + "/join", new { }); }
                    catch (ApiException ex) { Toast(ex.Message, "error"); return; }
                    catch (Exception ex) { Toast("加入失败：" + ex.Message, "error"); return; }
                }
                _groupId = gid; _groupDetail = null;
                await RefreshGroupsAsync();
                await LoadGroupDetailAsync(true);
            };
            c.Controls.Add(enter);
            enter.BringToFront();
            _y += gh + 10;
        }
        SetContentHeight(_y);
    }

    private void BuildGroupCreate()
    {
        var w = PW; var cH = 274;
        var c = Card(PX, _y, w, cH);
        c.Controls.Add(new Label { Text = "群名称", Font = Ui.F(9.2f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, UseMnemonic = false, Location = new Point(20, 16), Size = new Size(120, 20) });
        var nameIn = new UiInput("群名称（2~20 字）", 38, false, w - 40) { Location = new Point(20, 38), Size = new Size(w - 40, 38) };
        nameIn.Value = _gName;
        nameIn.ValueChanged += (_, _) => _gName = nameIn.Value;
        c.Controls.Add(nameIn);
        c.Controls.Add(new Label { Text = "群介绍", Font = Ui.F(9.2f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, UseMnemonic = false, Location = new Point(20, 86), Size = new Size(120, 20) });
        var descIn = new UiInput("群介绍（可选，最多 200 字）", 38, false, w - 40) { Location = new Point(20, 108), Size = new Size(w - 40, 38) };
        descIn.Value = _gDesc;
        descIn.ValueChanged += (_, _) => _gDesc = descIn.Value;
        c.Controls.Add(descIn);
        var pub = new CheckBox
        {
            Text = "公开群（可被搜索并自由加入）；不勾选为私密群（仅邀请）",
            Font = Ui.F(9.4f), ForeColor = TextC, BackColor = CardC, AutoSize = false, UseMnemonic = false,
            Location = new Point(20, 166), Size = new Size(w - 40, 26), Checked = _gPublic,
        };
        pub.CheckedChanged += (_, _) => _gPublic = pub.Checked;
        c.Controls.Add(pub);
        c.Controls.Add(new Label { Text = "人数上限：普通 100 人 / Support 支持者 500 人。群上限 20 个（每人）。", Font = Ui.F(8.8f), ForeColor = Muted, BackColor = CardC, AutoSize = false, UseMnemonic = false, Location = new Point(20, 210), Size = new Size(w - 40, 20) });
        _y += cH + 12;
        int bx = PX;
        var create = Btn("创建群组", UiKind.Primary, 38, "add");
        Add(create, bx, _y, create.Width, 38);
        bx += create.Width + 8;
        create.Click += async (_, _) =>
        {
            var n = _gName.Trim(); var ds = _gDesc.Trim();
            if (n.Length < 2 || n.Length > 20) { Toast("群名称需为 2~20 个字。", "warn"); return; }
            create.Enabled = false;
            try
            {
                var res = await App.Api.SendAsync(HttpMethod.Post, "api/groups", new { name = n, description = ds, isPublic = _gPublic });
                Toast("群组已创建。", "success");
                _gName = ""; _gDesc = ""; _groupView = "mine"; _groupsLoaded = false;
                var nid = res.Get("group") is { } gEl ? gEl.Str("id", "") : "";
                _groupId = nid; _groupDetail = null;
                await RefreshGroupsAsync();
                if (nid.Length > 0) await LoadGroupDetailAsync(true);
            }
            catch (ApiException ex) { create.Enabled = true; Toast(ex.Message, "error"); }
            catch (Exception ex) { create.Enabled = true; Toast("创建失败：" + ex.Message, "error"); }
        };
        var cancel = Btn("取消", UiKind.Ghost, 38);
        Add(cancel, bx, _y, cancel.Width, 38);
        cancel.Click += (_, _) => { _groupView = "mine"; Rebuild(); };
        _y += 38 + 16;
        SetContentHeight(_y);
    }

    private async Task GroupLeaveAsync(string gid, bool dissolve)
    {
        try
        {
            await App.Api.SendAsync(HttpMethod.Post, "api/groups/" + Uri.EscapeDataString(gid) + (dissolve ? "/dissolve" : "/leave"), new { });
            Toast(dissolve ? "群组已解散。" : "已退出群组。", "success");
            _groupDetail = null; _groupId = ""; _groupsLoaded = false;
            await RefreshGroupsAsync();
        }
        catch (ApiException ex) { Toast(ex.Message, "error"); }
        catch (Exception ex) { Toast("操作失败：" + ex.Message, "error"); }
    }

    private void BuildGroupDetail()
    {
        var w = PW;
        var d = _groupDetail!.Value;
        var grp = d.Get("group") is { ValueKind: JsonValueKind.Object } gEl ? gEl : d;
        var gid = grp.Str("id", _groupId);
        var name = grp.Str("name", "群组");
        var desc = grp.Str("description", "");
        var isPlaza = grp.Bool("isPlaza");
        var isPublic = grp.Bool("isPublic");
        var meEl = d.Get("me");
        var hasMe = meEl is { ValueKind: JsonValueKind.Object };
        var myRole = hasMe ? meEl!.Value.Str("role", grp.Str("myRole", "")) : grp.Str("myRole", "");
        var isOwner = myRole == "owner";
        var isAdmin = isOwner || myRole == "admin";
        var dnd = hasMe ? meEl!.Value.Bool("doNotDisturb", grp.Bool("doNotDisturb", false)) : grp.Bool("doNotDisturb", false);
        var memberCount = grp.Int("memberCount", _groupMembers.Count);
        var maxMembers = grp.Int("maxMembers", 0);
        var announcement = grp.Str("announcement", "");
        var myUid = App.User?.Uid ?? 0;

        // 头部
        var hh = 92;
        var hc = Card(PX, _y, w, hh);
        hc.Paint += (_, e) =>
        {
            var p = ThemeManager.Pal; var g2 = e.Graphics;
            Ui.Text(g2, name, Ui.F(15f, true), p.Text, new RectangleF(20, 12, w - 40, 30));
            float cx = 20;
            var cf = Ui.F(8.4f, true);
            void Chip(string text, Color fg, Color bg)
            {
                var sz = g2.MeasureString(text, cf);
                var r = new RectangleF(cx, 48, sz.Width + 16, 22);
                Ui.FillRound(g2, r, bg, 11);
                Ui.Text(g2, text, cf, fg, r, StringAlignment.Center);
                cx += r.Width + 6;
            }
            if (isPlaza) Chip("交友广场 · 全员大群", p.Accent, p.AccentSoft);
            else Chip(isPublic ? "公开群" : "私密群", isPublic ? p.Success : p.Muted, isPublic ? Color.FromArgb(28, 180, 110, 60) : p.CardAlt);
            Chip("成员 " + memberCount + (maxMembers > 0 ? "/" + maxMembers : ""), p.Muted, p.CardAlt);
            var roleLabel = isOwner ? "群主" : (myRole == "admin" ? "管理员" : (myRole.Length > 0 ? "成员" : "未加入"));
            Chip("我的身份：" + roleLabel, p.Muted, p.CardAlt);
            var sub = desc.Length > 0 ? desc : "群主：" + grp.Str("ownerName", "");
            Ui.Text(g2, sub, Ui.F(9f), p.Muted, new RectangleF(20, 74, w - 40, 18));
        };
        _y += hh + 10;

        if (announcement.Length > 0)
        {
            var ac = Card(PX, _y, w, 46);
            ac.Paint += (_, e) =>
            {
                var p = ThemeManager.Pal; var g2 = e.Graphics;
                Ui.FillRound(g2, new RectangleF(0, 0, ac.Width, ac.Height), p.AccentSoft, 12);
                Ui.Text(g2, "群公告：" + announcement.Replace("\r", " ").Replace("\n", " "), Ui.F(9f, true), p.Accent, new RectangleF(20, 0, ac.Width - 40, ac.Height));
            };
            _y += 46 + 10;
        }

        // 操作行
        int bx = PX;
        var back = Btn("返回列表", UiKind.Secondary, 34, "left");
        Add(back, bx, _y, back.Width, 34); bx += back.Width + 6;
        back.Click += async (_, _) => { _groupDetail = null; _groupId = ""; _groupsLoaded = false; await RefreshGroupsAsync(); };
        var refMsg = Btn("刷新", UiKind.Secondary, 34, "refresh");
        Add(refMsg, bx, _y, refMsg.Width, 34); bx += refMsg.Width + 6;
        refMsg.Click += async (_, _) => await LoadGroupMessagesAsync(true);
        var dndBtn = Btn(dnd ? "免打扰：开" : "免打扰：关", dnd ? UiKind.Soft : UiKind.Secondary, 34, "warning");
        Add(dndBtn, bx, _y, dndBtn.Width, 34); bx += dndBtn.Width + 6;
        dndBtn.Click += async (_, _) =>
        {
            try { await App.Api.SendAsync(HttpMethod.Post, "api/groups/" + Uri.EscapeDataString(gid) + "/settings", new { doNotDisturb = !dnd }); await LoadGroupDetailAsync(true); }
            catch (Exception ex) { Toast("操作失败：" + ex.Message, "error"); }
        };
        if (isAdmin)
        {
            var ann = Btn("发布公告", UiKind.Secondary, 34, "edit");
            Add(ann, bx, _y, ann.Width, 34); bx += ann.Width + 6;
            ann.Click += async (_, _) =>
            {
                var txt = Host.Prompt("发布群公告", "公告内容（最多 200 字，留空则清除公告）", announcement);
                if (txt is null) return;
                try { await App.Api.SendAsync(HttpMethod.Put, "api/groups/" + Uri.EscapeDataString(gid) + "/announcement", new { text = txt }); await LoadGroupDetailAsync(true); }
                catch (ApiException ex) { Toast(ex.Message, "error"); }
                catch (Exception ex) { Toast("操作失败：" + ex.Message, "error"); }
            };
        }
        if (isOwner && !isPlaza)
        {
            var tr = Btn("转让群主", UiKind.Secondary, 34, "people");
            Add(tr, bx, _y, tr.Width, 34); bx += tr.Width + 6;
            tr.Click += async (_, _) =>
            {
                var s = Host.Prompt("转让群主", "输入新群主的 UID（数字）");
                if (s is null) return;
                if (!int.TryParse(s.Trim(), out var tUid)) { Toast("UID 需为数字。", "warn"); return; }
                var target = _groupMembers.FirstOrDefault(x => x.Int("uid", 0) == tUid);
                if (target.ValueKind == JsonValueKind.Undefined) { Toast("该 UID 不在本群中。", "warn"); return; }
                if (!Host.Confirm("转让群主", "确定把群主转让给 " + target.Str("nickname", "") + " #" + tUid + " 吗？转让后你将成为普通成员。", "转让", true)) return;
                try { await App.Api.SendAsync(HttpMethod.Post, "api/groups/" + Uri.EscapeDataString(gid) + "/transfer", new { userId = target.Str("userId", "") }); Toast("已转让群主。", "success"); await RefreshGroupsAsync(); await LoadGroupDetailAsync(true); }
                catch (ApiException ex) { Toast(ex.Message, "error"); }
                catch (Exception ex) { Toast("操作失败：" + ex.Message, "error"); }
            };
        }
        if (!isPlaza && myRole.Length > 0)
        {
            var leave = Btn("退出群组", UiKind.Secondary, 34, "left");
            Add(leave, bx, _y, leave.Width, 34); bx += leave.Width + 6;
            leave.Click += async (_, _) =>
            {
                if (!Host.Confirm("退出群组", "确定退出「" + name + "」吗？", "退出", true)) return;
                await GroupLeaveAsync(gid, false);
            };
        }
        if (isOwner && !isPlaza)
        {
            var dis = Btn("解散群组", UiKind.Danger, 34, "delete");
            Add(dis, bx, _y, dis.Width, 34); bx += dis.Width + 6;
            dis.Click += async (_, _) =>
            {
                if (!Host.Confirm("解散群组", "确定解散「" + name + "」吗？解散后所有成员都会被移出，且不可恢复。", "解散", true)) return;
                await GroupLeaveAsync(gid, true);
            };
        }
        _y += 34 + 12;

        // 成员列表（可管理）
        var mh = 46 + Math.Max(1, _groupMembers.Count) * 44 + 8;
        var mc = Card(PX, _y, w, mh);
        mc.Controls.Add(new Label { Text = "群成员（" + memberCount + "）", Font = Ui.F(10f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, UseMnemonic = false, Location = new Point(16, 12), Size = new Size(240, 24) });
        var roleText = new Dictionary<string, string> { ["owner"] = "群主", ["admin"] = "管理员", ["member"] = "成员" };
        int my = 46;
        foreach (var m in _groupMembers)
        {
            var mem = m;
            var mUid = mem.Int("uid", 0);
            var mRole = mem.Str("role", "member");
            var mMuted = mem.Str("mutedUntil", "").Length > 0;
            var mUserId = mem.Str("userId", "");
            var row = new Panel { BackColor = CardC, Location = new Point(10, my), Size = new Size(w - 20, 40) };
            row.Paint += (_, e) =>
            {
                var p = ThemeManager.Pal; var g2 = e.Graphics;
                var nm = mem.Str("nickname", mem.Str("username", "?"));
                Ui.Text(g2, nm + "  #" + mUid, Ui.F(9.6f, true), p.Text, new RectangleF(8, 2, row.Width - 380, 20));
                var st = mem.Str("onlineStatus", "");
                var onl = st.Length > 0 ? (st == "single" ? "单人游戏" : st == "multi" ? "多人游戏" : st == "lan" ? "局域网" : st == "minigame" ? "小游戏" : st) : "在线";
                var line2 = (roleText.TryGetValue(mRole, out var rl) ? rl : mRole) + " · " + onl + (mMuted ? " · 已禁言" : "");
                Ui.Text(g2, line2, Ui.F(8.2f), mMuted ? p.Danger : p.Muted, new RectangleF(8, 21, row.Width - 380, 16));
            };
            row.Controls.Add(new UiIconBtn("chat", 26, "私聊") { Location = new Point(0, 0), Visible = false });

            if (isAdmin && mRole != "owner" && mUid != myUid)
            {
                int rx = row.Width - 6;
                UiButton AddRowBtn(string text, UiKind kind, Func<Task> act)
                {
                    var b = new UiButton(text, "", kind, 28);
                    rx -= b.Width;
                    b.Location = new Point(rx, 6);
                    rx -= 6;
                    row.Controls.Add(b);
                    b.Click += async (_, _) =>
                    {
                        try { await act(); }
                        catch (ApiException ex) { Toast(ex.Message, "error"); }
                        catch (Exception ex) { Toast("操作失败：" + ex.Message, "error"); }
                    };
                    return b;
                }
                AddRowBtn("移出", UiKind.Danger, async () =>
                {
                    if (!Host.Confirm("移出成员", "确定把 " + mem.Str("nickname", "?") + " 移出群组吗？", "移出", true)) return;
                    await App.Api.SendAsync(HttpMethod.Delete, "api/groups/" + Uri.EscapeDataString(gid) + "/members/" + Uri.EscapeDataString(mUserId));
                    Toast("已移出成员。", "success");
                    _groupDetail = null; await LoadGroupDetailAsync(true);
                });
                if (isOwner)
                {
                    var toRole = mRole == "admin" ? "member" : "admin";
                    AddRowBtn(mRole == "admin" ? "取消管理员" : "设为管理员", UiKind.Secondary, async () =>
                    {
                        await App.Api.SendAsync(HttpMethod.Post, "api/groups/" + Uri.EscapeDataString(gid) + "/members/" + Uri.EscapeDataString(mUserId) + "/role", new { role = toRole });
                        Toast("已更新成员角色。", "success");
                        await LoadGroupDetailAsync(true);
                    });
                }
                if (mMuted)
                {
                    AddRowBtn("解除禁言", UiKind.Secondary, async () =>
                    {
                        await App.Api.SendAsync(HttpMethod.Post, "api/groups/" + Uri.EscapeDataString(gid) + "/members/" + Uri.EscapeDataString(mUserId) + "/unmute", new { });
                        Toast("已解除禁言。", "success");
                        await LoadGroupDetailAsync(true);
                    });
                }
                else
                {
                    AddRowBtn("禁言", UiKind.Secondary, async () =>
                    {
                        var s = Host.Prompt("禁言成员", "禁言时长（分钟，1~43200），原因");
                        if (s is null) return;
                        var parts = s.Trim().Split(' ', 2);
                        if (!int.TryParse(parts[0], out var mins) || mins < 1 || mins > 43200) { Toast("时长需为 1~43200 分钟的数字。", "warn"); return; }
                        var rsn = parts.Length > 1 ? parts[1].Trim() : "";
                        await App.Api.SendAsync(HttpMethod.Post, "api/groups/" + Uri.EscapeDataString(gid) + "/members/" + Uri.EscapeDataString(mUserId) + "/mute", new { durationMinutes = mins, reason = rsn });
                        Toast("已禁言 " + mins + " 分钟。", "success");
                        await LoadGroupDetailAsync(true);
                    });
                }
            }
            mc.Controls.Add(row);
            my += 44;
        }
        if (_groupMembers.Count == 0)
            mc.Controls.Add(new Label { Text = "暂无成员信息。", Font = Ui.F(9f), ForeColor = Muted, BackColor = CardC, AutoSize = false, UseMnemonic = false, Location = new Point(16, 50), Size = new Size(240, 22) });
        _y += mh + 10;

        // 群聊
        int chatH = 430;
        var cc = Card(PX, _y, w, chatH);
        cc.Controls.Add(new Label { Text = "群聊 · " + name, Font = Ui.F(10f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, UseMnemonic = false, Location = new Point(16, 10), Size = new Size(w - 32, 24) });
        var transcript = new TextBox
        {
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, BackColor = ThemeManager.Pal.CardAlt, ForeColor = ThemeManager.Pal.Text,
            Font = Ui.F(9.6f), Location = new Point(12, 42), Size = new Size(w - 24, chatH - 100), TabStop = false,
        };
        var sb = new System.Text.StringBuilder();
        foreach (var m in _groupMessages)
        {
            var mine = m.Bool("mine");
            var who = (mine ? "我" : m.Str("nickname", "?")) + " #" + m.Int("uid", 0);
            var ts = DateTimeOffset.TryParse(m.Str("createdAt", ""), out var dt) ? dt.ToLocalTime().ToString("MM-dd HH:mm") : "";
            sb.AppendLine("【" + who + "】 " + ts);
            sb.AppendLine(m.Bool("isDeleted") ? "【该消息因违规已被管理员删除】" : m.Str("text", ""));
            sb.AppendLine();
        }
        transcript.Text = sb.Length > 0 ? sb.ToString().TrimEnd() : "还没有群消息，来说第一句吧。";
        transcript.SelectionStart = transcript.TextLength;
        transcript.ScrollToCaret();
        cc.Controls.Add(transcript);
        var msgIn = new UiInput("输入群消息（1~1000 字）…", 36, false, 200) { Location = new Point(12, chatH - 48), Size = new Size(w - 220, 36) };
        msgIn.Value = _groupMsgDraft;
        msgIn.ValueChanged += (_, _) => _groupMsgDraft = msgIn.Value;
        var send = Btn("发送", UiKind.Primary, 36, "right");
        send.Location = new Point(w - send.Width - 12, chatH - 48);
        send.Click += async (_, _) =>
        {
            var text = msgIn.Value.Trim();
            if (text.Length == 0) return;
            try
            {
                await App.Api.SendAsync(HttpMethod.Post, "api/groups/" + Uri.EscapeDataString(gid) + "/messages", new { text });
                _groupMsgDraft = "";
                await LoadGroupMessagesAsync(true);
            }
            catch (ApiException ex) { Toast(ex.Message, "error"); }
            catch (Exception ex) { Toast("发送失败：" + ex.Message, "error"); }
        };
        cc.Controls.Add(msgIn); cc.Controls.Add(send);
        _y += chatH + 14;
        SetContentHeight(_y);
    }
}
