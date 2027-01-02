using System.Text.Json;

namespace MChub.App.Pages;

/// <summary>个人主页：基础资料、支持者信息、个性签名、离线头像；可查看他人主页（按用户名）。</summary>
public sealed class ProfilePage : PageBase
{
    private string? _username;        // null = 自己
    private string _viewName = "";
    private JsonElement? _profile;
    private string _error = "";
    private bool _loading;
    private int _seq;
    private JsonElement? _hubClaim;
    private bool _hubClaimLoaded;
    private string _hubIssueDraft = "";
    private bool _hubBusy;

    public ProfilePage(IPageHost host) : base(host) { }

    public override void OnShow(object? arg)
    {
        if (arg is string s && !string.IsNullOrWhiteSpace(s)) { _username = s.Trim(); }
        else if (arg is null) { _username = null; }
        _profile = null; _error = "";
        _hubClaim = null; _hubClaimLoaded = false; _hubIssueDraft = "";
        Rebuild();
        _ = LoadAsync();
        _ = App.FetchGrowthAsync();
        _ = RefreshGrowthAsync();
        if (_username is null) _ = LoadHubClaimAsync();
    }

    public override void OnHide() { _seq++; }

    /// <summary>v9.3.0 A04：读取「Hub 协助者」申请状态（仅本人）。</summary>
    private async Task LoadHubClaimAsync()
    {
        try
        {
            var res = await App.Api.SendAsync(HttpMethod.Get, "api/growth/hub-claim");
            _hubClaim = res.Get("claim") is { ValueKind: JsonValueKind.Object } c ? c.Clone() : null;
        }
        catch { _hubClaim = null; }
        _hubClaimLoaded = true;
        if (Visible && _username is null) Rebuild();
    }

    private async Task RefreshGrowthAsync()
    {
        await Task.Delay(250);
        try { if (Visible && _username is null) Rebuild(); } catch { }
    }

    private string TargetName => !string.IsNullOrWhiteSpace(_username) ? _username! : (App.User?.Username ?? "");

    private async Task LoadAsync()
    {
        var name = TargetName;
        if (name.Length == 0) { _error = ""; _loading = false; Rebuild(); return; }
        _loading = true;
        var seq = ++_seq;
        if (_profile is null) Rebuild();
        try
        {
            var res = await App.Api.SendAsync(HttpMethod.Get, "api/users/" + Uri.EscapeDataString(name), auth: false, timeoutMs: 12000);
            if (seq != _seq) return;
            _profile = res;
            _error = "";
        }
        catch (ApiException ex)
        {
            if (seq != _seq) return;
            _profile = null; _error = ex.Status == 404 ? "没有找到这个玩家。" : ex.Message;
        }
        catch (Exception ex)
        {
            if (seq != _seq) return;
            _profile = null; _error = "加载失败：" + ex.Message;
        }
        _loading = false;
        if (Visible) Rebuild();
    }

    protected override void Build()
    {
        var w = PW;
        _y = Head("MCHUB · 个人主页", "个人主页", "MChub 玩家资料：等级、经验、支持者徽章与个性签名。") + 4;

        // 按用户名查看
        var look = Card(PX, _y, w, 64);
        var input = new UiInput("输入 UID、用户名或昵称查看主页…", 36, false, 300) { Location = new Point(16, 13), Size = new Size(340, 36) };
        var go = Btn("查看主页", UiKind.Primary, 36, "user");
        go.Location = new Point(366, 14);
        go.Click += async (_, _) =>
        {
            var n = input.Value.Trim();
            if (n.Length == 0) return;
            _username = n;
            _profile = null; _error = "";
            Rebuild();
            await LoadAsync();
        };
        look.Controls.Add(input); look.Controls.Add(go);
        if (!string.IsNullOrWhiteSpace(_username))
        {
            var back = Btn("看自己的主页", UiKind.Ghost, 32, "user");
            back.Location = new Point(366 + go.Width + 8, 16);
            back.Click += async (_, _) => { _username = null; _profile = null; _error = ""; Rebuild(); await LoadAsync(); };
            look.Controls.Add(back);
        }
        _y += 76;

        var name = TargetName;
        if (name.Length == 0)
        {
            // 未登录且没指定用户名
            var c = Card(PX, _y, w, 180);
            c.Paint += (_, e) =>
            {
                var p = ThemeManager.Pal; var g = e.Graphics;
                Ui.Text(g, "登录后查看你的个人主页", Ui.F(14f, true), p.Text, new RectangleF(0, 40, c.Width, 30), StringAlignment.Center);
                Ui.Text(g, "MChub 账号可以同步好友、聊天、收藏与云端设置。", Ui.F(9.4f), p.Muted, new RectangleF(0, 74, c.Width, 24), StringAlignment.Center);
            };
            var lb = Btn("登录 / 注册", UiKind.Primary, 38, "lock", 130);
            lb.Location = new Point(w / 2 + PX - 65, _y + 108);
            lb.Click += (_, _) => Host.ShowLogin();
            Controls.Add(lb);
            lb.BringToFront();
            _y += 180 + 20;
            SetContentHeight(_y);
            return;
        }

        if (_loading && _profile is null)
        {
            Lbl("正在加载个人主页…", 10f, false, Muted, PX, _y + 6, w, 24);
            _y += 40;
            SetContentHeight(_y);
            return;
        }
        if (_profile is null)
        {
            var c = Card(PX, _y, w, 120);
            c.Paint += (_, e) => { var p = ThemeManager.Pal; Ui.Text(e.Graphics, _error.Length > 0 ? _error : "加载失败", Ui.F(10f), p.Danger, new RectangleF(20, 0, c.Width - 40, c.Height), StringAlignment.Center); };
            var retry = Btn("重试", UiKind.Secondary, 34, "refresh");
            retry.Location = new Point(PX + 20, _y + 78);
            retry.Click += async (_, _) => await LoadAsync();
            Controls.Add(retry);
            retry.BringToFront();
            _y += 120 + 20;
            SetContentHeight(_y);
            return;
        }

        var d = _profile.Value;
        var uname = d.Str("username", name);
        var nickname = d.Str("nickname", "");
        if (nickname.Length == 0) nickname = uname;
        var uid = d.Int("uid", 0);
        var onlineStatus = d.Str("onlineStatus", "");
        var level = d.Int("level", 1);
        var exp = d.Int("experience", 0);
        var isSupport = d.Bool("isSupport");
        var sig = d.Str("signature", "");
        var created = d.Str("createdAt", "");
        var avatarUrl = d.Str("avatarUrl", "");
        var pid = d.Str("id", "");
        var isSelf = App.User is not null && (pid.Length > 0 ? string.Equals(App.User.Id.ToString(), pid, StringComparison.OrdinalIgnoreCase) : string.Equals(App.User.Username, uname, StringComparison.OrdinalIgnoreCase));
        var offlineAvatars = d.Arr("offlineAvatars");

        // 资料卡
        var hh = 230;
        var pc = Card(PX, _y, w, hh);
        var avatarRect = new RectangleF(28, 30, 104, 104);
        pc.Paint += (_, e) =>
        {
            var p = ThemeManager.Pal; var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            // 头像底
            using (var bg = new SolidBrush(p.AccentSoft)) g.FillEllipse(bg, avatarRect);
            var img = AvatarFor(isSelf, uname, avatarUrl, offlineAvatars);
            if (img is not null)
            {
                using var clip = new System.Drawing.Drawing2D.GraphicsPath(); clip.AddEllipse(avatarRect);
                var st = g.Save(); g.SetClip(clip); AvatarPainter.DrawImageCover(g, img, avatarRect); g.Restore(st);
            }
            else
            {
                using var clip = new System.Drawing.Drawing2D.GraphicsPath(); clip.AddEllipse(avatarRect);
                var st = g.Save(); g.SetClip(clip); AvatarPainter.DrawOffline(g, avatarRect, uname); g.Restore(st);
            }
            Ui.Text(g, nickname, Ui.F(19f, true), p.Text, new RectangleF(156, 26, 400, 36));
            Ui.Text(g, "@" + uname + "  #" + uid, Ui.F(9f), p.Muted, new RectangleF(156, 62, 400, 18));
            float cx = 156;
            var chipFont = Ui.F(8.6f, true);
            void Chip(string text, Color fg, Color bg)
            {
                var sz = g.MeasureString(text, chipFont);
                var r = new RectangleF(cx, 82, sz.Width + 18, 24);
                Ui.FillRound(g, r, bg, 12);
                Ui.Text(g, text, chipFont, fg, r, StringAlignment.Center);
                cx += r.Width + 8;
            }
            Chip("Lv." + level, p.Accent, p.AccentSoft);
            if (isSupport) Chip("Support 支持者", Color.FromArgb(255, 180, 120, 10), Color.FromArgb(40, 250, 200, 80));
            if (!isSelf && onlineStatus.Length > 0) Chip(OnlineLabel(onlineStatus), Color.FromArgb(28, 160, 110, 60), Color.FromArgb(30, 40, 200, 120));
            if (isSelf) Chip("这是你", p.Muted, p.CardAlt);
            Ui.Text(g, "经验值 " + exp + " EXP", Ui.F(9.6f), p.Text, new RectangleF(156, 112, 300, 22));
            var join = TryFormatDate(created);
            Ui.Text(g, join.Length > 0 ? "注册时间 " + join : "", Ui.F(9f), p.Muted, new RectangleF(156, 138, 360, 22));
            Ui.Text(g, "个性签名：" + (sig.Length > 0 ? sig : "还没有个性签名。"), Ui.F(9.6f), sig.Length > 0 ? p.Text : p.Faint, new RectangleF(156, 166, w - 190, 24));
            // 等级/经验小字说明
            Ui.Text(g, "经验来源：活跃天 +10~20 EXP、与好友互发 10 条消息 +10、打开世界 5 分钟 +10、成为 Support +200（每日首次触发才发放）。", Ui.F(8.4f), p.Faint, new RectangleF(28, 198, w - 56, 20));
        };
        _y += hh + 14;

        // 成长与成就（本人）
        if (isSelf)
        {
            var gr = App.Growth;
            var grown = gr is { ValueKind: JsonValueKind.Object };
            var ch = grown ? 366 : 100;
            var gc = Card(PX, _y, w, ch);
            gc.Paint += (_, e) =>
            {
                var p = ThemeManager.Pal; var g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                Ui.Text(g, "成长与成就", Ui.F(11f, true), p.Text, new RectangleF(20, 12, 300, 24));
                Ui.Text(g, "活跃天、与好友互发消息、每天打开世界都能获得经验；成就会在解锁时弹出通知，仅自己可见。", Ui.F(8.8f), p.Faint, new RectangleF(20, 40, w - 40, 20));
                var gq = App.Growth;
                if (gq is not { ValueKind: JsonValueKind.Object } gv)
                {
                    Ui.Text(g, "正在加载成长数据…", Ui.F(9.4f), p.Muted, new RectangleF(20, 64, w - 40, 22));
                    return;
                }
                var okC = Color.FromArgb(110, 210, 170);
                var lv = gv.Int("level", 1); var ex = gv.Int("experience", 0);
                var inLv = gv.Int("inLevel", 0); var need = Math.Max(1, gv.Int("need", 60));
                var unl = gv.Int("unlockedCount", 0); var tot = Math.Max(1, gv.Int("totalCount", 12));
                Ui.Text(g, "Lv." + lv + "    经验 " + ex + " EXP", Ui.F(11.5f, true), p.Text, new RectangleF(20, 66, 360, 24));
                var bar = new RectangleF(20, 96, w - 40, 10);
                Ui.FillRound(g, bar, p.CardAlt, 5);
                var frac = Math.Clamp(inLv / (double)need, 0, 1);
                if (frac > 0.01) Ui.FillRound(g, new RectangleF(bar.X, bar.Y, Math.Max(10, (float)(bar.Width * frac)), bar.Height), p.Accent, 5);
                Ui.Text(g, "本级 " + inLv + " / " + need + " EXP，升到下一级还需 " + Math.Max(0, need - inLv) + " EXP（升级所需 y = 50x + 10，x ≤ 9；y = 100，x ≥ 9）", Ui.F(8.6f), p.Muted, new RectangleF(20, 112, w - 40, 20));
                void Src(float sy, string label, string prog, bool done, string hint)
                {
                    Ui.Text(g, (done ? "✓ " : "○ ") + label, Ui.F(9.6f, true), done ? okC : p.Text, new RectangleF(20, sy, 180, 22));
                    Ui.Text(g, prog, Ui.F(9f, true), done ? okC : p.Muted, new RectangleF(200, sy, 170, 22));
                    Ui.Text(g, hint, Ui.F(8.4f), p.Faint, new RectangleF(380, sy, w - 400, 22));
                }
                Src(144, "活跃天", gv.Bool("todayActive") ? "已领取" : "待领取", gv.Bool("todayActive"), "每日首次登录（或打开任意页面）自动 +10~20 EXP");
                Src(172, "好友互发消息", gv.Int("chatCount", 0) + " / 10 条", gv.Bool("todayChat"), "今日与好友互发满 10 条消息 +10 EXP");
                Src(200, "每天打开世界", gv.Int("worldMinutes", 0) + " / 5 分钟", gv.Bool("todayWorld"), "今日打开世界累计满 5 分钟 +10 EXP");
                // 成就
                Ui.Text(g, "成就  " + unl + " / " + tot, Ui.F(10.5f, true), p.Text, new RectangleF(20, 238, 300, 22));
                var abar = new RectangleF(20, 266, w - 40, 10);
                Ui.FillRound(g, abar, p.CardAlt, 5);
                if (unl > 0) Ui.FillRound(g, new RectangleF(abar.X, abar.Y, Math.Max(10, (float)(abar.Width * unl / tot)), abar.Height), okC, 5);
                var names = new List<string>();
                var lockedCount = 0;
                foreach (var a in gv.Arr("achievements"))
                {
                    if (a.Bool("unlocked")) names.Add(a.Str("name", ""));
                    else lockedCount++;
                }
                Ui.Text(g, names.Count > 0 ? "已解锁：" + string.Join("、", names.Take(10)) + (names.Count > 10 ? " …" : "") : "还没有解锁成就：累计登录 30 天、等级达到 10 级、拥有 10 个好友……都在等你。", Ui.F(8.8f), names.Count > 0 ? p.Text : p.Muted, new RectangleF(20, 284, w - 40, 40));
                Ui.Text(g, "未解锁 " + lockedCount + " 项（部分为隐藏成就，解锁前不显示条件与名称）。", Ui.F(8.4f), p.Faint, new RectangleF(20, 332, w - 40, 20));
            };
            _y += ch + 14;

            // v9.3.0 A04：Hub 协助者 —— 提交 GitHub issue 链接 → 管理员审核 → 授予成就
            {
                var claim = _hubClaim;
                var cst = claim is { ValueKind: JsonValueKind.Object } cv ? cv.Str("status", "") : "";
                var showForm = _hubClaimLoaded && cst != "pending" && cst != "approved";
                var hubH = showForm ? 136 : 104;
                var hc = Card(PX, _y, w, hubH);
                hc.Paint += (_, e) =>
                {
                    var p = ThemeManager.Pal; var g = e.Graphics;
                    var okC = Color.FromArgb(110, 210, 170);
                    Ui.Text(g, "Hub 协助者", Ui.F(10.5f, true), p.Text, new RectangleF(20, 12, 300, 22));
                    Ui.Text(g, "在 MChub 的 GitHub 反馈一个 issue 并被标记完成 → 在这里提交 issue 链接，管理员审核通过后授予该成就。", Ui.F(8.6f), p.Muted, new RectangleF(20, 36, w - 40, 20));
                    var cc = _hubClaim;
                    string st; Color col;
                    if (!_hubClaimLoaded) { st = "正在读取申请状态…"; col = p.Muted; }
                    else if (cc is not { ValueKind: JsonValueKind.Object } c2) { st = "还没有提交过申请。"; col = p.Muted; }
                    else if (c2.Str("status", "") == "approved") { st = "✓ 申请已通过，已授予「Hub 协助者」成就。"; col = okC; }
                    else if (c2.Str("status", "") == "pending") { st = "⏳ 已提交申请，等待管理员审核：" + c2.Str("issueUrl", ""); col = p.Accent; }
                    else { st = "上次申请被驳回" + (c2.Str("reviewNote", "").Length > 0 ? "：" + c2.Str("reviewNote", "") : "") + "；可修改链接后重新提交。"; col = p.Danger; }
                    Ui.Text(g, st, Ui.F(8.8f), col, new RectangleF(20, 56, w - 40, 20));
                };
                if (showForm)
                {
                    var inUrl = new UiInput("粘贴 GitHub issue 链接，如 https://github.com/md3team/mchub/issues/1", 36, false, w - 40 - 110) { Location = new Point(20, 86), Size = new Size(w - 40 - 110, 36), Value = _hubIssueDraft };
                    inUrl.ValueChanged += (_, _) => _hubIssueDraft = inUrl.Value ?? "";
                    var submit = Btn("提交申请", UiKind.Primary, 36, "send");
                    submit.Location = new Point(w - 20 - 100, 86);
                    submit.Size = new Size(100, 36);
                    submit.Enabled = !_hubBusy;
                    submit.Click += async (_, _) =>
                    {
                        var url = _hubIssueDraft.Trim();
                        if (url.Length < 12) { Toast("请先粘贴你的 GitHub issue 链接。", "warn"); return; }
                        _hubBusy = true; submit.Enabled = false;
                        try
                        {
                            await App.Api.SendAsync(HttpMethod.Post, "api/growth/hub-claim", new { issueUrl = url });
                            Toast("已提交「Hub 协助者」申请，等待管理员审核。", "success");
                            _hubBusy = false;
                            await LoadHubClaimAsync();
                        }
                        catch (ApiException ex) { _hubBusy = false; submit.Enabled = true; Toast(ex.Message, "error"); }
                        catch (Exception ex) { _hubBusy = false; submit.Enabled = true; Toast("提交失败：" + ex.Message, "error"); }
                    };
                    hc.Controls.Add(inUrl); hc.Controls.Add(submit);
                }
                _y += hubH + 14;
            }
        }

        // 支持者权益
        var sc = Card(PX, _y, w, 88);
        sc.Paint += (_, e) =>
        {
            var p = ThemeManager.Pal; var g = e.Graphics;
            Ui.Text(g, isSupport ? "Support 支持者" : "支持者体系", Ui.F(10.5f, true), p.Text, new RectangleF(20, 12, 300, 24));
            Ui.Text(g, isSupport
                ? "感谢支持！已解锁全部主题配色、个性签名、自定义背景等权益。"
                : "成为 Support 支持者可解锁全部主题配色、个性签名与更多权益（设置 → 主题颜色 → 兑换 Support）。", Ui.F(9.2f), p.Muted, new RectangleF(20, 40, w - 40, 22));
            Ui.Text(g, "支持月数徽章：1~4 月 1 颗爱心 · 5~12 月 2 颗爱心 · 12 月以上 3 颗爱心", Ui.F(8.8f), p.Faint, new RectangleF(20, 62, w - 40, 20));
        };
        _y += 88 + 14;

        // 个性签名编辑（本人）
        if (isSelf)
        {
            var ec = Card(PX, _y, w, 112);
            ec.Controls.Add(new Label { Text = "个性签名", Font = Ui.F(10f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(20, 12), Size = new Size(200, 24), UseMnemonic = false });
            var sigInput = new UiInput("写一句个性签名（最多 100 字）…", 36, false, 360) { Location = new Point(20, 42), Size = new Size(400, 36), Value = App.Store.Settings.Signature };
            if (!App.Support) { sigInput.ReadOnly = true; sigInput.Value = sig; }
            var save = Btn(App.Support ? "保存签名" : "仅 Support 可修改", UiKind.Primary, 36, "save");
            save.Location = new Point(432, 42);
            save.Enabled = App.Support;
            save.Click += async (_, _) =>
            {
                var v = sigInput.Value.Trim();
                if (v.Length > 100) { Toast("个性签名最多 100 个字", "error"); return; }
                try
                {
                    await App.Api.SendAsync(HttpMethod.Put, "api/me/settings", new { signature = v });
                    App.Store.Settings.Signature = v; App.SaveLocal();
                    Toast("个性签名已保存", "success");
                    await LoadAsync();
                }
                catch (ApiException ex) { Toast(ex.Message, "error"); }
                catch (Exception ex) { Toast("保存失败：" + ex.Message, "error"); }
            };
            ec.Controls.Add(sigInput); ec.Controls.Add(save);
            if (!App.Support)
                ec.Controls.Add(new Label { Text = "个性签名仅 Support 用户可修改。", Font = Ui.F(8.6f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, 84), Size = new Size(500, 20), UseMnemonic = false });
            _y += 112 + 14;
        }
        else if (App.User is not null)
        {
            var add = Btn("加为好友", UiKind.Primary, 36, "add");
            Add(add, PX, _y, 130, 36);
            add.Click += async (_, _) =>
            {
                try
                {
                    await App.Api.SendAsync(HttpMethod.Post, "api/friends/requests", new { username = uname });
                    Toast("好友请求已发送。", "success");
                }
                catch (ApiException ex) { Toast(ex.Message, "error"); }
                catch (Exception ex) { Toast("发送失败：" + ex.Message, "error"); }
            };
            _y += 36 + 14;
        }

        // 离线账号头像（本人）
        if (isSelf)
        {
            var oc = Card(PX, _y, w, 118);
            oc.Controls.Add(new Label { Text = "Minecraft 离线账号头像", Font = Ui.F(10f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(20, 12), Size = new Size(300, 24), UseMnemonic = false });
            oc.Controls.Add(new Label
            {
                Text = "当前离线用户名：" + (App.OfflineUsername.Length > 0 ? App.OfflineUsername : "（未设置）") + "。未上传头像时，会按用户名自动生成专属像素脸；上传后保存在本机并同步到 MChub 账号。",
                Font = Ui.F(8.9f), ForeColor = Muted, BackColor = CardC, AutoSize = false, Location = new Point(20, 40), Size = new Size(w - 40, 22), UseMnemonic = false,
            });
            var up = Btn("更换离线头像", UiKind.Secondary, 34, "image");
            up.Location = new Point(20, 72);
            up.Click += async (_, _) =>
            {
                using var dlg = new OpenFileDialog { Title = "选择离线头像图片", Filter = "图片文件|*.png;*.jpg;*.jpeg;*.webp;*.bmp|所有文件|*.*", CheckFileExists = true };
                if (dlg.ShowDialog(Host.Window) != DialogResult.OK) return;
                var name = App.OfflineUsername.Trim();
                if (name.Length == 0) { Toast("请先在 设置 → 账号管理 中设置离线用户名。", "error"); return; }
                var ok = await App.SaveOfflineAvatarAsync(name, dlg.FileName);
                Toast(ok ? "离线头像已保存。" : "头像保存失败（请确认图片有效）。", ok ? "success" : "error");
                if (ok) await LoadAsync();
            };
            oc.Controls.Add(up);
            var goSet = Btn("账号设置", UiKind.Ghost, 34, "settings");
            goSet.Location = new Point(20 + up.Width + 8, 72);
            goSet.Click += (_, _) => Host.Navigate("settings");
            oc.Controls.Add(goSet);
            _y += 118 + 14;
        }

        // 离线头像列表
        if (offlineAvatars.Count > 0)
        {
            var tc = Card(PX, _y, w, 170);
            tc.Controls.Add(new Label { Text = "离线账号头像", Font = Ui.F(10f, true), ForeColor = TextC, BackColor = CardC, AutoSize = false, Location = new Point(20, 12), Size = new Size(300, 24), UseMnemonic = false });
            int x = 20, y = 46;
            for (int i = 0; i < offlineAvatars.Count && i < 8; i++)
            {
                var oa = offlineAvatars[i];
                var on = oa.Str("offlineName", "");
                var ou = oa.Str("url", "");
                var pn = new Panel { BackColor = Color.Transparent, Location = new Point(x, y), Size = new Size(96, 104) };
                var nameCapture = on;
                pn.Paint += (_, e) =>
                {
                    var p = ThemeManager.Pal; var g = e.Graphics;
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    var r = new RectangleF(24, 0, 48, 48);
                    var img = AvatarPainter.LoadRemote(ou);
                    using var clip = new System.Drawing.Drawing2D.GraphicsPath(); clip.AddEllipse(r);
                    var st = g.Save(); g.SetClip(clip);
                    if (img is not null) AvatarPainter.DrawImageCover(g, img, r); else AvatarPainter.DrawOffline(g, r, nameCapture);
                    g.Restore(st);
                    Ui.Text(g, nameCapture, Ui.F(8.4f), p.Muted, new RectangleF(0, 54, 96, 20), StringAlignment.Center);
                };
                tc.Controls.Add(pn);
                x += 104;
            }
            _y += 170 + 14;
        }

        _y += 10;
        SetContentHeight(_y);
    }

    private static string TryFormatDate(string iso)
    {
        return DateTimeOffset.TryParse(iso, out var d) ? d.ToLocalTime().ToString("yyyy-MM-dd") : "";
    }

    private static string OnlineLabel(string status) => status switch
    {
        "single" => "单人游戏中",
        "multi" => "多人游戏中",
        "lan" => "局域网联机中",
        "minigame" => "小游戏中",
        "online" => "在线",
        _ => "离线",
    };

    private static Image? AvatarFor(bool isSelf, string uname, string avatarUrl, List<JsonElement> offlineAvatars)
    {
        if (isSelf)
        {
            // 本机离线头像优先（与本机优先同步策略一致）
            var local = App.OfflineAvatarPath(App.OfflineUsername);
            if (local is not null)
            {
                try { using var fs = File.OpenRead(local); using var im = Image.FromStream(fs); return new Bitmap(im); } catch { }
            }
        }
        // 服务器离线头像（按离线用户名）
        if (isSelf)
        {
            var name = App.OfflineUsername;
            foreach (var oa in offlineAvatars)
            {
                if (string.Equals(oa.Str("offlineName", ""), name, StringComparison.OrdinalIgnoreCase))
                {
                    var im = AvatarPainter.LoadRemote(oa.Str("url", ""));
                    if (im is not null) return im;
                }
            }
        }
        if (!string.IsNullOrEmpty(avatarUrl))
        {
            var im = AvatarPainter.LoadRemote(avatarUrl);
            if (im is not null) return im;
        }
        return null;
    }
}
