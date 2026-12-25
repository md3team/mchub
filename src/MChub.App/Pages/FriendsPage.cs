using System.Text.Json;

namespace MChub.App.Pages;

/// <summary>好友与私聊（原生）：好友请求、好友列表、聊天、标签/备注、删除。</summary>
public sealed class FriendsPage : PageBase
{
    private List<JsonElement> _friends = new();
    private List<JsonElement> _requests = new();
    private List<JsonElement> _messages = new();
    private string _selectedId = "";
    private bool _loaded, _loading;
    private string _error = "";
    private bool _msgLoading;

    public FriendsPage(IPageHost host) : base(host) { }

    public override void OnShow(object? arg)
    {
        if (arg is string s) _selectedId = s;
        Rebuild();
        _ = RefreshAllAsync();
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
        _y = Head("MCHUB · 好友", "好友与私聊", "好友、私聊与好友请求都在这里。") + 2;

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
}
