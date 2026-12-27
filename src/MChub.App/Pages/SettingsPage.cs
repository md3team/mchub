using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Text.Json;

namespace MChub.App.Pages;

/// <summary>设置页（原生版）：左侧分类列表 + 右侧内容区。对应旧网页版 设置 / 账号管理 / Java / 组件 / 好友 / 社区新闻 / 隐藏分 / 主题 / 语言 / 版本隔离 / 下载 / 内存 / 标语 / 关于。</summary>
public sealed class SettingsPage : PageBase
{
    private static readonly (string Key, string Icon, string TitleKey)[] Cats =
    {
        ("account", "user", "settings.cat.account"),
        ("java", "zoom", "settings.cat.java"),
        ("widgets", "list", "settings.cat.widgets"),
        ("friends", "people", "settings.cat.friends"),
        ("news", "globe", "settings.cat.news"),
        ("score", "lock", "settings.cat.score"),
        ("theme", "shirt", "settings.cat.theme"),
        ("language", "globe", "settings.cat.language"),
        ("isolation", "folder", "settings.cat.isolation"),
        ("download", "download", "settings.cat.download"),
        ("memory", "zoom", "settings.cat.memory"),
        ("terms", "flag", "settings.cat.terms"),
        ("about", "info", "settings.cat.about"),
    };

    private string _cat = "account";
    private int _cx, _cw;

    // java
    private bool _javaLoading, _javaLoaded, _javaBusy;
    private JsonElement? _javaInfo;
    private string _javaOverride = "";

    // friends
    private bool _friendsLoading, _friendsLoaded, _friendsBusy;
    private List<JsonElement> _friends = new();
    private List<JsonElement> _friendRequests = new();
    private string _friendsError = "";

    // score
    private bool _scoreLoading, _scoreLoaded;
    private JsonElement? _score;
    private string _scoreError = "";

    // terms
    private bool _termsLoading, _termsLoaded;
    private List<JsonElement> _publicTerms = new();
    private List<JsonElement> _adminTerms = new();
    private TermDraft? _draft;
    private sealed class TermDraft
    {
        public string Id = "", Text = "", Category = "daily", FestivalName = "", Tag = "";
        public int Weight = 1;
        public bool Active = true;
    }

    // memory
    private bool _memLoading, _memLoaded;
    private double _memTotalMb, _memLauncherMb, _memGameMb;

    public SettingsPage(IPageHost host) : base(host) { }

    public override void OnShow(object? arg)
    {
        if (arg is string s && Cats.Any(c => c.Key == s)) _cat = s;
        base.OnShow(arg);
        _ = LoadForAsync(_cat);
    }

    public override void OnHide() { }

    // ------------------------------------------------------------------ async loads

    private async Task LoadForAsync(string cat)
    {
        try
        {
            if (cat == "java" && !_javaLoaded && !_javaLoading)
            {
                _javaLoading = true;
                try { var r = await BridgeReq("java-info", null, 30000); _javaInfo = r; _javaOverride = JStr(r, "override") ?? ""; }
                catch (Exception ex) { Toast(ex.Message, "error"); }
                _javaLoaded = true; _javaLoading = false;
                if (_cat == cat && Visible) Rebuild();
            }
            else if (cat == "friends" && !_friendsLoaded && !_friendsLoading)
            {
                _friendsLoading = true;
                _friendsError = "";
                try
                {
                    if (App.User is not null)
                    {
                        _friends = AsList(await App.Api.SendAsync(HttpMethod.Get, "api/friends"));
                        _friendRequests = AsList(await App.Api.SendAsync(HttpMethod.Get, "api/friends/requests"));
                    }
                    _friendsLoaded = true;
                }
                catch (Exception ex) { _friendsError = ex.Message; }
                _friendsLoading = false;
                if (_cat == cat && Visible) Rebuild();
            }
            else if (cat == "score" && !_scoreLoaded && !_scoreLoading)
            {
                _scoreLoading = true;
                _scoreError = "";
                try
                {
                    _score = await App.Api.SendAsync(HttpMethod.Get, "api/hidden-score");
                    _scoreLoaded = true;
                }
                catch (Exception ex) { _scoreError = ex.Message; if (ex is ApiException ae && ae.Status == 401) _score = null; }
                _scoreLoading = false;
                if (_cat == cat && Visible) Rebuild();
            }
            else if (cat == "terms" && !_termsLoaded && !_termsLoading)
            {
                _termsLoading = true;
                try
                {
                    _publicTerms = AsList(await App.Api.SendAsync(HttpMethod.Get, "api/terms?includeReligion=true", auth: false));
                    if (App.IsAdmin)
                    {
                        _adminTerms = AsList(await App.Api.SendAsync(HttpMethod.Get, "api/admin/terms"));
                    }
                    _termsLoaded = true;
                }
                catch (Exception ex) { Toast(ex.Message, "error"); _termsLoaded = true; }
                _termsLoading = false;
                if (_cat == cat && Visible) Rebuild();
            }
            else if (cat == "memory" && !_memLoaded && !_memLoading)
            {
                _memLoading = true;
                try
                {
                    var st = await BridgeReq("status", null, 15000);
                    var d = st.Get("data") ?? st;
                    _memTotalMb = d.Dbl("totalMemoryMb");
                    _memLauncherMb = d.Dbl("launcherMemoryMb");
                    _memGameMb = d.Dbl("gameMemoryMb");
                    _memLoaded = true;
                }
                catch { _memLoaded = true; }
                _memLoading = false;
                if (_cat == cat && Visible) Rebuild();
            }
        }
        catch (Exception ex)
        {
            _javaLoading = _friendsLoading = _scoreLoading = _termsLoading = _memLoading = false;
            if (_cat == cat && Visible) { Toast(ex.Message, "error"); Rebuild(); }
        }
    }

    private static List<JsonElement> AsList(JsonElement e) => e.ValueKind == JsonValueKind.Array ? e.EnumerateArray().Select(x => x.Clone()).ToList() : new List<JsonElement>();

    // ------------------------------------------------------------------ build

    protected override void Build()
    {
        Head(T("nav.settingsEyebrow"), T("nav.settings") + " · " + T(Cats.First(c => c.Key == _cat).TitleKey), T("settings.sub"));
        var top = _y + 2;
        var sideW = 236;
        _cw = Math.Max(420, PW - sideW - 20);
        _cx = PX + sideW + 20;

        var listCard = Card(PX, top, sideW, Cats.Length * 42 + 14);
        var cy = top + 8;
        foreach (var c in Cats)
        {
            var row = new SettingsRow(c.Key, c.Icon, T(c.TitleKey), c.Key == _cat) { Location = new Point(PX + 8, cy), Size = new Size(sideW - 16, 38) };
            row.Clicked += key => { if (_cat == key) return; _cat = key; Rebuild(); _ = LoadForAsync(key); };
            Controls.Add(row);
            row.BringToFront();
            cy += 42;
        }

        _y = top;
        switch (_cat)
        {
            case "account": PaneAccount(); break;
            case "java": PaneJava(); break;
            case "widgets": PaneWidgets(); break;
            case "friends": PaneFriends(); break;
            case "news": PaneNews(); break;
            case "score": PaneScore(); break;
            case "theme": PaneTheme(); break;
            case "language": PaneLanguage(); break;
            case "isolation": PaneIsolation(); break;
            case "download": PaneDownload(); break;
            case "memory": PaneMemory(); break;
            case "terms": PaneTerms(); break;
            case "about": PaneAbout(); break;
        }
        SetContentHeight(Math.Max(_y + 40, top + listCard.Height + 30));
    }

    // ------------------------------------------------------------------ control helpers

    private Label CL(Control parent, string text, int x, int y, int w, int h = 24, float size = 9.5f, bool bold = false, Color? color = null)
    {
        var l = Ui.Label(text, size, bold, color ?? TextC);
        l.AutoSize = false;
        l.AutoEllipsis = true;
        l.UseMnemonic = false;
        l.BackColor = parent.BackColor;
        l.Location = new Point(x, y);
        l.Size = new Size(Math.Max(10, w), Math.Max(10, h));
        parent.Controls.Add(l);
        return l;
    }

    private UiButton CB(Control parent, string text, UiKind kind, int x, int y, int w = 0, int h = 36, string glyph = "")
    {
        var b = Btn(text, kind, h, glyph);
        if (w > 0) b.Width = Math.Max(b.Width, w);
        b.Location = new Point(x, y);
        parent.Controls.Add(b);
        return b;
    }

    private UiInput CI(Control parent, string placeholder, int x, int y, int w, int h = 38, string value = "", bool password = false, bool multiline = false)
    {
        var i = new UiInput(placeholder, h, password, w, multiline) { Location = new Point(x, y), Size = new Size(w, h), Value = value };
        parent.Controls.Add(i);
        return i;
    }

    private UiToggle CT(Control parent, int x, int y, bool initial)
    {
        var t = new UiToggle(initial) { Location = new Point(x, y), Size = new Size(42, 24) };
        parent.Controls.Add(t);
        return t;
    }

    private int Header(string title, string? sub = null, string? icon = null)
    {
        var h = string.IsNullOrEmpty(sub) ? 54 : 78;
        var card = Card(_cx, _y, _cw, h);
        if (!string.IsNullOrEmpty(icon)) { var ic = new IconBox(icon!, 26) { Location = new Point(20, 15), Size = new Size(26, 26), BackColor = card.BackColor }; card.Controls.Add(ic); CL(card, title, 56, 13, _cw - 80, 28, 12.5f, true); }
        else CL(card, title, 20, 14, _cw - 40, 28, 12.5f, true);
        if (!string.IsNullOrEmpty(sub)) CL(card, sub, 20, 44, _cw - 40, 28, 9.2f, false, Muted);
        _y += h + 12;
        return _y;
    }

    private void CardEnd(int cardTop, int cardHeight, int gap = 12)
    {
        _y = cardTop + cardHeight + gap;
    }

    // ------------------------------------------------------------------ account

    private async Task DeleteAccountAsync(string mode)
    {
        if (App.User is null) return;
        var modeLabel = mode == "clear" ? "清除所有数据" : "永久注销";
        if (!Host.Confirm("注销账号 · " + modeLabel,
            mode == "clear"
                ? "确定清除你的所有数据并注销账号吗？此操作不可恢复；原邮箱与用户名可重新注册。"
                : "确定永久注销账号吗？此操作不可恢复；用户名与邮箱将保留且不可再注册，任何人无法登录或查找到该账号。",
            "继续", true)) return;
        var pwd = Host.Prompt("验证密码", "请输入当前账号密码以确认「" + modeLabel + "」", "", true);
        if (pwd is null) return;
        try
        {
            await App.Api.SendAsync(HttpMethod.Post, "api/me/delete", new { mode, password = pwd });
            Toast("账号已" + (mode == "clear" ? "清除数据并注销" : "永久注销") + "，已退出登录。", "success");
            (Host as MainForm)?.DoLogout();
        }
        catch (ApiException ex) { Toast(ex.Message, "error"); }
        catch (Exception ex) { Toast("注销失败：" + ex.Message, "error"); }
    }

    private void PaneAccount()
    {
        var x = _cx; var w = _cw;
        var u = App.User;

        // 平台账号
        var c1 = Card(x, _y, w, 156);
        CL(c1, T("settings.accountTitle"), 20, 14, w - 40, 24, 11.5f, true);
        if (u == null)
        {
            CL(c1, T("settings.loginRequired"), 20, 52, w - 40, 26, 12f, true);
            CL(c1, T("settings.accountLoginSub"), 20, 82, w - 40, 24, 9.3f, false, Muted);
            var login = CB(c1, T("settings.loginNow"), UiKind.Primary, 20, 108, 130, 36, "user");
            login.Click += (_, _) => Host.ShowLogin();
        }
        else
        {
            var av = new PlatformAvatar { User = u, Location = new Point(20, 48), Size = new Size(58, 58) };
            c1.Controls.Add(av);
            CL(c1, u.Display + "  #" + u.Uid + "   " + T("settings.level") + u.Level, 92, 46, w - 490, 26, 12.5f, true);
            CL(c1, "@" + u.Username + "  ·  " + T("settings.accountEmail") + "：" + u.Email + "   ·   " + T("profile.experience") + " " + u.Experience, 92, 76, w - 490, 22, 9f, false, Muted);
            var tagChip = Ui.Chip(u.IsSupport ? "Support" : (u.IsAdmin ? "Admin" : "Lv." + u.Level));
            tagChip.BackColor = CardC; tagChip.ForeColor = u.IsSupport ? ColorTranslator.FromHtml("#9a6a00") : Accent;
            tagChip.Location = new Point(92, 108); c1.Controls.Add(tagChip);
            var chipX = 92 + tagChip.Width + 8;
            if (u.OnlineRestricted)
            {
                var rc = Ui.Chip("在线功能已停用");
                rc.BackColor = CardC; rc.ForeColor = ThemeManager.Pal.Danger;
                rc.Location = new Point(chipX, 108); c1.Controls.Add(rc);
                chipX += rc.Width + 6;
            }
            if (u.IsMuted)
            {
                var mc2 = Ui.Chip("禁言中");
                mc2.BackColor = CardC; mc2.ForeColor = ThemeManager.Pal.Danger;
                mc2.Location = new Point(chipX, 108); c1.Controls.Add(mc2);
            }

            var bx = w - 372;
            var prof = CB(c1, T("profile.open"), UiKind.Primary, bx, 54, 116, 34, "user"); prof.Click += (_, _) => Host.OpenProfile();
            var refresh = CB(c1, T("settings.accountRefresh"), UiKind.Secondary, bx + 124, 54, 104, 34, "refresh");
            refresh.Click += async (_, _) =>
            {
                try { var r = await App.Api.SendAsync(HttpMethod.Get, "api/me"); App.ApplyUser(AuthUser.From(r)); Toast(T("settings.accountRefreshed"), "success"); Rebuild(); }
                catch (Exception ex) { Toast(T("settings.accountRefreshFailed") + "：" + ex.Message, "error"); }
            };
            var logout = CB(c1, T("settings.logout"), UiKind.Danger, bx + 236, 54, 100, 34, "undo");
            logout.Click += (_, _) => { if (Host.Confirm(T("settings.logout"), T("settings.logout") + "？", T("settings.logout"), true)) (Host as MainForm)?.DoLogout(); };
        }
        _y += 168;

        if (u != null)
        {
            // 修改邮箱
            var ce = Card(x, _y, w, 148);
            CL(ce, T("settings.changeEmail"), 20, 14, w - 40, 24, 11.5f, true);
            CL(ce, T("settings.changeEmailSub"), 20, 40, w - 40, 22, 9f, false, Muted);
            var ne = CI(ce, T("settings.newEmail"), 20, 76, 290);
            var pe = CI(ce, T("settings.currentPassword"), 322, 76, 220, 38, "", true);
            var be = CB(ce, T("settings.emailSave"), UiKind.Primary, 556, 77, 112, 36);
            be.Click += async (_, _) =>
            {
                var email = ne.Value.Trim();
                if (email.Length == 0) { Toast(T("login.needEmail"), "error"); return; }
                if (pe.Value.Length == 0) { Toast(T("settings.needPassword"), "error"); return; }
                try
                {
                    be.Enabled = false;
                    await App.Api.SendAsync(HttpMethod.Post, "api/me/email", new { password = pe.Value, newEmail = email });
                    var old = App.User?.Email ?? "";
                    if (App.User != null) App.User.Email = email;
                    var acc = App.Store.Accounts.FirstOrDefault(a => a.Email.Equals(old, StringComparison.OrdinalIgnoreCase));
                    if (acc != null) { acc.Email = email; App.Store.ActiveEmail = email; }
                    App.SaveLocal(); App.RaiseUser();
                    Toast(T("settings.emailSaved"), "success"); Rebuild();
                }
                catch (Exception ex) { Toast(ex.Message, "error"); }
                finally { be.Enabled = true; }
            };
            _y += 160;

            // 修改密码
            var cp = Card(x, _y, w, 172);
            CL(cp, T("settings.changePassword"), 20, 14, w - 40, 24, 11.5f, true);
            CL(cp, T("settings.changePasswordSub"), 20, 40, w - 40, 22, 9f, false, Muted);
            var pc = CI(cp, T("settings.currentPasswordPh"), 20, 76, 210, 38, "", true);
            var pn = CI(cp, T("settings.newPasswordPh"), 242, 76, 210, 38, "", true);
            var pc2 = CI(cp, T("settings.confirmPassword"), 464, 76, 210, 38, "", true);
            var bp = CB(cp, T("settings.passwordSave"), UiKind.Primary, 20, 122, 120, 36);
            bp.Click += async (_, _) =>
            {
                var cur = pc.Value; var nxt = pn.Value; var cf = pc2.Value;
                if (cur.Length == 0) { Toast(T("settings.needPassword"), "error"); return; }
                if (nxt.Length < 8) { Toast(T("settings.newPasswordPh"), "error"); return; }
                if (nxt != cf) { Toast(T("settings.passwordMismatch"), "error"); return; }
                try
                {
                    bp.Enabled = false;
                    await App.Api.SendAsync(HttpMethod.Post, "api/me/password", new { currentPassword = cur, newPassword = nxt });
                    Toast(T("settings.passwordSaved"), "success");
                    pc.Value = ""; pn.Value = ""; pc2.Value = "";
                }
                catch (Exception ex) { Toast(ex.Message, "error"); }
                finally { bp.Enabled = true; }
            };
            _y += 184;
        }

        if (u != null)
        {
            // 昵称与 UID
            var cn = Card(x, _y, w, 132);
            CL(cn, "昵称与 UID", 20, 14, w - 40, 24, 11.5f, true);
            CL(cn, "你的 UID 是 #" + u.Uid + "（注册时系统分配，不可修改）；昵称 2~16 个字，与所有用户名/昵称全局唯一（不区分大小写），每 30 天只能修改一次。", 20, 40, w - 40, 22, 9f, false, Muted);
            var nn = CI(cn, "输入新昵称（2~16 个字）", 20, 76, 300);
            nn.Value = u.Display;
            var bn = CB(cn, "保存昵称", UiKind.Primary, 332, 77, 116, 36, "save");
            bn.Click += async (_, _) =>
            {
                var nick = nn.Value.Trim();
                if (nick.Length < 2 || nick.Length > 16) { Toast("昵称需为 2~16 个字。", "warn"); return; }
                if (nick == u.Display) { Toast("昵称没有变化。", "warn"); return; }
                try
                {
                    bn.Enabled = false;
                    await App.Api.SendAsync(HttpMethod.Post, "api/me/nickname", new { nickname = nick });
                    await App.RefreshMeAsync();
                    Toast("昵称已修改。", "success");
                    Rebuild();
                }
                catch (ApiException ex) { Toast(ex.Message, "error"); }
                catch (Exception ex) { Toast("修改失败：" + ex.Message, "error"); }
                finally { bn.Enabled = true; }
            };
            var br = CB(cn, "查看社区规则与隐私协议", UiKind.Secondary, 460, 77, 210, 36, "edit");
            br.Click += (_, _) => (Host as MainForm)?.ShowRulesDialogAsync(requireAccept: false);
            _y += 132 + 12;

            // 注销账号
            var cd = Card(x, _y, w, 162);
            CL(cd, "注销账号", 20, 14, w - 40, 24, 11.5f, true);
            CL(cd, "注销方式一「清除所有数据」：删除用户名、邮箱、头像、好友、聊天、收藏等全部数据，原邮箱/用户名可重新注册。", 20, 42, w - 40, 20, 9f, false, Muted);
            CL(cd, "注销方式二「永久注销」：保留用户名与邮箱且不可再注册，任何人无法登录或查找到该账号；对外显示为已注销用户。", 20, 66, w - 40, 20, 9f, false, Muted);
            var dc = CB(cd, "清除所有数据", UiKind.Danger, 20, 92, 130, 36, "delete");
            dc.Click += async (_, _) => await DeleteAccountAsync("clear");
            var dp = CB(cd, "永久注销", UiKind.Danger, 160, 92, 110, 36, "delete");
            dp.Click += async (_, _) => await DeleteAccountAsync("permanent");
            CL(cd, "注销前需验证当前密码；合规记录（举报、处罚、审计）会按法规保留。", 20, 136, w - 40, 20, 8.6f, false, ThemeManager.Pal.Faint);
            _y += 162 + 12;
        }

        // 离线 Minecraft 账号与离线头像
        var offName = App.OfflineUsername;
        var off = Card(x, _y, w, 262);
        CL(off, T("settings.offlineTitle"), 20, 14, w - 40, 24, 11.5f, true);
        CL(off, T("settings.offlineSub"), 20, 40, w - 40, 22, 9f, false, Muted);
        var preview = new OfflineAvatarPreview { Name = offName, Location = new Point(20, 76), Size = new Size(88, 88) };
        off.Controls.Add(preview);
        CL(off, T("settings.offlineName"), 128, 72, 240, 22, 9.3f, false, Muted);
        var nameInp = CI(off, T("start.usernamePlaceholder"), 128, 96, 252, 38, offName);
        var nameSave = CB(off, T("common.save"), UiKind.Primary, 390, 97, 86, 36, "save");
        nameSave.Click += async (_, _) =>
        {
            var n = nameInp.Value.Trim();
            if (!System.Text.RegularExpressions.Regex.IsMatch(n, "^[A-Za-z0-9_]{1,16}$")) { Toast(T("settings.offlineNameInvalid"), "error"); return; }
            try { await BridgeReq("set-config", new { offlineUsername = n }, 10000); } catch { }
            App.Config.OfflineUsername = n;
            try { App.Config.Save(); } catch { }
            App.RaiseUser();
            Toast(T("settings.offlineNameSaved"), "success");
            Rebuild();
        };
        CL(off, T("settings.offlineAvatar"), 20, 180, 100, 22, 9.3f, false, Muted);
        CL(off, T("settings.offlineAvatarHint"), 20, 202, w - 40, 22, 8.8f, false, Muted);
        var choose = CB(off, T("settings.offlineAvatarChoose"), UiKind.Secondary, 128, 178, 140, 34, "image");
        choose.Click += async (_, _) =>
        {
            using var dlg = new OpenFileDialog { Filter = "图片|*.png;*.jpg;*.jpeg;*.webp;*.bmp", Title = T("settings.offlineAvatarChoose"), CheckFileExists = true };
            if (dlg.ShowDialog(Host.Window) != DialogResult.OK) return;
            try
            {
                var nm = App.OfflineUsername;
                if (_curName.Length > 0) nm = _curName;
                await App.SaveOfflineAvatarAsync(nm, dlg.FileName);
                App.RaiseOfflineAvatar();
                Toast(T("profile.avatarSaved"), "success");
                Rebuild();
            }
            catch (Exception ex) { Toast(T("profile.avatarFailed") + "：" + ex.Message, "error"); }
        };
        var reset = CB(off, T("settings.offlineAvatarReset"), UiKind.Ghost, 280, 178, 140, 34, "undo");
        reset.Click += async (_, _) =>
        {
            var nm = _curName.Length > 0 ? _curName : App.OfflineUsername;
            try { var p = App.OfflineAvatarPath(nm); if (File.Exists(p)) File.Delete(p); } catch { }
            App.Store.OfflineAvatars.Remove(nm); App.SaveLocal();
            if (App.User != null) { try { await App.Api.SendAsync(HttpMethod.Delete, "api/me/offline-avatars/" + Uri.EscapeDataString(nm)); } catch { } }
            App.RaiseOfflineAvatar();
            Toast(T("settings.offlineAvatarResetDone"), "success");
            Rebuild();
        };
        _y += 274;

        // 已保存的账号
        var saved = App.Store.Accounts.Where(a => a.Remember).ToList();
        if (saved.Count > 0)
        {
            var h = 82 + saved.Count * 58;
            var c2 = Card(x, _y, w, h);
            CL(c2, T("settings.savedTitle"), 20, 14, w - 40, 24, 11.5f, true);
            CL(c2, T("settings.savedSub"), 20, 40, w - 40, 20, 9f, false, Muted);
            var ry = 70;
            foreach (var acc in saved)
            {
                var accRef = acc;
                var active = App.User != null && acc.Email.Equals(App.User.Email, StringComparison.OrdinalIgnoreCase);
                CL(c2, acc.Username.Length > 0 ? acc.Username : T("settings.unknownUser"), 20, ry, 190, 22, 10f, true);
                CL(c2, acc.Email, 20, ry + 23, 230, 18, 8.4f, false, Muted);
                if (active) CL(c2, T("profile.self"), 170, ry, 60, 22, 8.8f, false, Accent);
                CL(c2, T("settings.autoLogin"), 250, ry + 4, 86, 20, 8.8f, false, Muted);
                var tg = CT(c2, 338, ry + 2, acc.AutoLogin);
                tg.CheckedChanged += (_, _) => { accRef.AutoLogin = tg.Checked; App.SaveLocal(); Toast(T("settings.autoLoginSaved"), "success"); };
                if (!active)
                {
                    var sw = CB(c2, T("settings.switch"), UiKind.Secondary, 396, ry + 2, 76, 32);
                    sw.Click += async (_, _) => await SwitchAccountAsync(accRef);
                }
                var rm = CB(c2, T("settings.removeAccount"), UiKind.Ghost, 480, ry + 2, 76, 32);
                rm.Click += (_, _) =>
                {
                    if (App.User != null && accRef.Email.Equals(App.User.Email, StringComparison.OrdinalIgnoreCase)) { Toast(T("settings.logout"), "error"); return; }
                    App.Store.Accounts.Remove(accRef); if (App.Store.ActiveEmail == accRef.Email) App.Store.ActiveEmail = "";
                    App.SaveLocal(); Toast(T("settings.accountRemoved"), "success"); Rebuild();
                };
                ry += 58;
            }
            _y += h + 12;
        }
    }

    private string _curName = "";

    private async Task SwitchAccountAsync(SavedAccount acc)
    {
        try
        {
            App.Api.Token = acc.Token;
            App.Api.RefreshToken = acc.RefreshToken;
            App.Store.ActiveEmail = acc.Email;
            var me = await App.Api.SendAsync(HttpMethod.Get, "api/me");
            App.ApplyUser(AuthUser.From(me));
            var info = await App.Api.SendAsync(HttpMethod.Get, "api/me/settings");
            if (info.ValueKind == JsonValueKind.Object)
            {
                var s = App.Store.Settings;
                if (info.Str("language").Length > 0) s.Language = info.Str("language");
                if (info.Str("themeColor").Length > 0) s.ThemeColor = info.Str("themeColor");
                if (info.Str("backgroundId").Length > 0) s.BackgroundId = info.Str("backgroundId");
                s.ShowTerms = info.Bool("showTerms", s.ShowTerms);
                s.NewsEmail = info.Bool("newsEmail", s.NewsEmail);
                s.ShowReligionTerms = info.Bool("showReligionTerms", s.ShowReligionTerms);
                s.VersionIsolation = info.Str("versionIsolation", s.VersionIsolation);
                s.DownloadSpeedLimitKb = info.Int("downloadSpeedLimitKb", s.DownloadSpeedLimitKb);
                s.MemoryGb = info.Dbl("memoryGb", s.MemoryGb);
                s.Signature = info.Str("signature", s.Signature);
                App.SaveLocal();
                I18n.Load(s.Language);
                App.ApplyTheme();
            }
            Toast(T("settings.switched", ("name", acc.Username.Length > 0 ? acc.Username : acc.Email)), "success");
            Host.RefreshChrome();
            Rebuild();
        }
        catch (Exception ex) { Toast(T("settings.savedExpired") + "：" + ex.Message, "error"); }
    }

    // ------------------------------------------------------------------ java

    private void PaneJava()
    {
        var x = _cx; var w = _cw;
        var hdr = Header(T("settings.javaTitle"), T("settings.javaSub"), "zoom");
        var javas = new List<JsonElement>();
        if (_javaInfo is { } ji && ji.ValueKind == JsonValueKind.Object) javas = ji.Arr("javas");
        var h = 110 + Math.Max(1, javas.Count) * 58 + 52;
        var c = Card(x, _y, w, h);
        if (_javaLoading) { CL(c, T("settings.javaLoading"), 20, 56, w - 40, 24, 10f, false, Muted); }
        else if (javas.Count == 0)
        {
            CL(c, T("settings.javaEmpty"), 20, 54, w - 40, 24, 11f, true);
            CL(c, T("settings.javaEmptySub"), 20, 82, w - 40, 22, 9f, false, Muted);
        }
        else
        {
            var ry = 54;
            foreach (var j in javas)
            {
                var p = j.Str("path"); var major = j.Int("major"); var vendor = j.Str("vendor");
                var isDefault = _javaOverride.Length > 0 ? p.Equals(_javaOverride, StringComparison.OrdinalIgnoreCase) : ry == 54;
                CL(c, "Java " + major + (vendor.Length > 0 ? "  ·  " + vendor : ""), 20, ry, 260, 22, 10f, true);
                CL(c, p, 20, ry + 23, w - 360, 18, 8.2f, false, Muted);
                if (isDefault) { CL(c, T("settings.javaCurrent"), w - 300, ry + 4, 70, 20, 8.5f, true, Accent); }
                if (!isDefault)
                {
                    var sb = CB(c, T("settings.javaDefault"), UiKind.Secondary, w - 214, ry + 6, 96, 32);
                    var pp = p;
                    sb.Click += async (_, _) => { try { await BridgeReq("java-set", new { path = pp }, 15000); _javaInfo = await BridgeReq("java-info", null, 30000); _javaOverride = JStr(_javaInfo.Value, "override") ?? pp; Toast(T("settings.javaDefaultSet"), "success"); Rebuild(); } catch (Exception ex) { Toast(ex.Message, "error"); } };
                }
                var rb = CB(c, T("settings.delete"), UiKind.Ghost, w - 112, ry + 6, 72, 32);
                var pp2 = p;
                rb.Click += async (_, _) => { try { await BridgeReq("java-set", new { path = "" }, 15000); _javaInfo = await BridgeReq("java-info", null, 30000); _javaOverride = JStr(_javaInfo.Value, "override") ?? ""; Rebuild(); } catch (Exception ex) { Toast(ex.Message, "error"); } };
                ry += 58;
            }
        }
        // actions
        var ay = h - 50;
        var add = CB(c, T("settings.javaAdd"), UiKind.Secondary, 20, ay, 126, 34, "folder");
        add.Click += async (_, _) =>
        {
            try { await BridgeReq("pick-java", null, 120000); _javaInfo = await BridgeReq("java-info", null, 30000); _javaOverride = JStr(_javaInfo.Value, "override") ?? ""; Toast(T("settings.javaAdded"), "success"); Rebuild(); }
            catch (Exception ex) { Toast(ex.Message, "error"); }
        };
        var dl = CB(c, T("settings.javaDownload21"), UiKind.Secondary, 156, ay, 126, 34, "download");
        dl.Click += async (_, _) =>
        {
            if (_javaBusy) return; _javaBusy = true; dl.Enabled = false;
            try { await BridgeReq("java-download", new { major = 21 }, 600000); _javaInfo = await BridgeReq("java-info", null, 30000); _javaOverride = JStr(_javaInfo.Value, "override") ?? ""; Toast(T("settings.javaDownloaded"), "success"); }
            catch (Exception ex) { Toast(ex.Message, "error"); }
            _javaBusy = false;
            if (Visible) Rebuild();
        };
        var auto = CT(c, w - 56, ay + 6, App.Config.AutoDownloadJava);
        auto.CheckedChanged += async (_, _) =>
        {
            App.Config.AutoDownloadJava = auto.Checked;
            try { App.Config.Save(); await BridgeReq("set-config", new { autoDownloadJava = auto.Checked }, 8000); } catch { }
            Toast(T("settings.javaAutoSaved"), "success");
        };
        CL(c, T("settings.javaAuto"), w - 300, ay + 3, 200, 22, 9.3f, false);
        CL(c, T("settings.javaAutoSub"), w - 300, ay + 22, 238, 18, 8.3f, false, Muted);
        _y += h + 12;
    }

    // ------------------------------------------------------------------ widgets

    private void PaneWidgets()
    {
        var x = _cx; var w = _cw;
        Header(T("settings.widgetsTitle"), T("settings.widgetsSub"), "list");

        var c = Card(x, _y, w, 84 + WidgetStore.Defs.Length * 54 + 50);
        CL(c, T("settings.widgetsManage"), 20, 14, w - 40, 24, 11.5f, true);
        CL(c, T("settings.widgetsManageSub"), 20, 40, w - 40, 22, 8.8f, false, Muted);
        var ry = 74;
        foreach (var d in WidgetStore.Defs)
        {
            var has = WidgetStore.Has(d.Type);
            var ib = new IconBox(d.Icon, 26) { Location = new Point(20, ry + 8), Size = new Size(26, 26), BackColor = CardC };
            c.Controls.Add(ib);
            CL(c, T(d.NameKey), 56, ry + 4, 200, 22, 10f, true);
            CL(c, T(d.DescKey), 56, ry + 26, w - 300, 18, 8.4f, false, Muted);
            if (has)
            {
                CL(c, T("settings.widgetsOn"), w - 210, ry + 12, 70, 20, 8.6f, true, SuccessC);
                var rb = CB(c, T("settings.widgetsRemove"), UiKind.Secondary, w - 132, ry + 6, 100, 32, "close");
                var tt = d.Type;
                rb.Click += (_, _) => { WidgetStore.Remove(tt); WidgetStore.RaiseChanged(); Toast(T("settings.widgetRemoved"), "success"); Rebuild(); };
            }
            else
            {
                var ab = CB(c, T("settings.widgetsAdd"), UiKind.Primary, w - 132, ry + 6, 100, 32, "add");
                var tt = d.Type;
                ab.Click += (_, _) => { WidgetStore.Add(tt); WidgetStore.RaiseChanged(); Toast(T("settings.widgetAdded"), "success"); Rebuild(); };
            }
            ry += 54;
        }
        var reset = CB(c, T("settings.widgetsReset"), UiKind.Danger, 20, ry + 6, 140, 34, "undo");
        reset.Click += (_, _) =>
        {
            if (!Host.Confirm(T("settings.widgetsReset"), T("settings.widgetsResetBody"), T("common.confirm"), true)) return;
            WidgetStore.Reset(); WidgetStore.RaiseChanged(); Toast(T("settings.widgetsResetDone"), "success"); Rebuild();
        };
        _y += c.Height + 12;
    }

    // ------------------------------------------------------------------ friends

    private void PaneFriends()
    {
        var x = _cx; var w = _cw;
        Header(T("settings.friendsTitle"), T("settings.friendsSub"), "people");
        if (App.User == null)
        {
            var c0 = Card(x, _y, w, 132);
            CL(c0, T("settings.friendsLogin"), 20, 30, w - 40, 26, 12f, true);
            CL(c0, T("settings.friendsLoginSub"), 20, 60, w - 40, 22, 9.3f, false, Muted);
            var lb = CB(c0, T("settings.loginNow"), UiKind.Primary, 20, 88, 120, 34, "user");
            lb.Click += (_, _) => Host.ShowLogin();
            _y += 144; return;
        }
        if (_friendsLoading) { var cl = Card(x, _y, w, 70); CL(cl, T("common.loading"), 20, 24, 200, 24, 10f, false, Muted); _y += 82; return; }
        if (_friendsError.Length > 0) { var ce = Card(x, _y, w, 80); CL(ce, T("settings.friendsSub") + " — " + _friendsError, 20, 26, w - 40, 26, 9.5f, false, DangerC); _y += 92; }

        // 请求
        var reqH = 64 + Math.Max(1, _friendRequests.Count) * 54;
        var cr = Card(x, _y, w, reqH);
        CL(cr, T("settings.friendsRequests"), 20, 14, w - 40, 24, 11f, true);
        CL(cr, T("settings.friendRequestSub"), 20, 38, w - 40, 20, 8.6f, false, Muted);
        if (_friendRequests.Count == 0) CL(cr, "— " + T("settings.friendsEmpty"), 20, 70, w - 40, 22, 9f, false, Muted);
        var ry = 66;
        foreach (var r in _friendRequests)
        {
            var id = r.Str("id"); var from = r.Str("fromUsername");
            CL(cr, from, 20, ry + 2, 220, 22, 10f, true);
            var acc = CB(cr, T("settings.friendAccept"), UiKind.Primary, w - 220, ry, 84, 32, "check");
            acc.Click += async (_, _) => { try { await App.Api.SendAsync(HttpMethod.Post, "api/friends/requests/" + id + "/accept", new { }); Toast(T("settings.friendAccepted"), "success"); _friendsLoaded = false; await LoadForAsync("friends"); Rebuild(); } catch (Exception ex) { Toast(ex.Message, "error"); } };
            var ign = CB(cr, T("settings.friendIgnore"), UiKind.Ghost, w - 128, ry, 72, 32);
            ign.Click += async (_, _) => { try { await App.Api.SendAsync(HttpMethod.Delete, "api/friends/requests/" + id); Toast(T("settings.friendIgnored"), "success"); _friendsLoaded = false; await LoadForAsync("friends"); Rebuild(); } catch (Exception ex) { Toast(ex.Message, "error"); } };
            ry += 54;
        }
        _y += reqH + 12;

        // 好友列表
        var listH = 64 + Math.Max(1, _friends.Count) * 58 + 8;
        var cf = Card(x, _y, w, listH);
        CL(cf, T("settings.friendsCount", ("count", _friends.Count.ToString())), 20, 14, w - 40, 24, 11f, true);
        if (_friends.Count == 0) CL(cf, T("settings.friendsEmpty"), 20, 70, w - 40, 22, 9f, false, Muted);
        var fy = 58;
        foreach (var f in _friends)
        {
            var fRef = f;
            var fname = f.Str("username"); var online = f.Bool("online"); var remark = f.Str("remark"); var tag = f.Str("tag", "normal");
            var disp = remark.Length > 0 ? remark + "（" + fname + "）" : fname;
            CL(cf, disp, 20, fy + 2, 220, 22, 10f, true);
            CL(cf, (online ? "● " : "○ ") + T("settings.level") + f.Int("level") + "  ·  " + TagText(tag), 20, fy + 24, 300, 18, 8.4f, false, online ? SuccessC : Muted);
            var ed = CB(cf, T("settings.friendEdit"), UiKind.Secondary, w - 250, fy + 6, 76, 32, "edit");
            ed.Click += async (_, _) => await EditFriendAsync(fRef);
            var dl = CB(cf, T("settings.friendDelete"), UiKind.Ghost, w - 162, fy + 6, 76, 32, "delete");
            dl.Click += async (_, _) =>
            {
                if (!Host.Confirm(T("settings.friendDeleteTitle"), T("settings.friendDeleteBody", ("name", fname)), T("settings.friendDelete"), true)) return;
                try { await App.Api.SendAsync(HttpMethod.Delete, "api/friends/" + f.Str("id")); Toast(T("settings.friendDeleted"), "success"); _friendsLoaded = false; await LoadForAsync("friends"); Rebuild(); } catch (Exception ex) { Toast(ex.Message, "error"); }
            };
            fy += 58;
        }
        _y += listH + 12;

        var wrap = Card(x, _y, w, 62);
        var g = CB(wrap, T("settings.gotoFriends"), UiKind.Secondary, 20, 14, 130, 34, "people");
        g.Click += (_, _) => Host.Navigate("channel/friends");
        var rf = CB(wrap, T("common.refresh"), UiKind.Ghost, 162, 14, 90, 34, "refresh");
        rf.Click += async (_, _) => { _friendsLoaded = false; await LoadForAsync("friends"); Rebuild(); };
        _y += 74;
    }

    private static string TagText(string tag) => tag switch
    {
        "special" => I18n.T("settings.friendTagSpecial"),
        "mute" => I18n.T("settings.friendTagMute"),
        _ => I18n.T("settings.friendTagNormal"),
    };

    private async Task EditFriendAsync(JsonElement f)
    {
        var id = f.Str("id"); var fname = f.Str("username");
        var remark = Host.Prompt(T("settings.friendTagTitle", ("name", fname)), T("settings.friendRemark"), f.Str("remark"));
        if (remark is null) return;
        var tag = f.Str("tag", "normal");
        var cur = tag switch { "special" => T("settings.friendTagSpecial"), "mute" => T("settings.friendTagMute"), _ => T("settings.friendTagNormal") };
        var next = Host.Prompt(T("settings.friendTagTitle", ("name", fname)), T("settings.friendTag") + "：" + T("settings.friendTagNormal") + " / " + T("settings.friendTagSpecial") + " / " + T("settings.friendTagMute"), cur);
        if (next is null) return;
        var nt = next.Contains(T("settings.friendTagSpecial")) ? "special" : next.Contains(T("settings.friendTagMute")) ? "mute" : "normal";
        try
        {
            await App.Api.SendAsync(HttpMethod.Put, "api/friends/" + id + "/tag", new { tag = nt, remark = (remark ?? "").Trim() });
            Toast(T("settings.friendTagSaved"), "success");
            _friendsLoaded = false; await LoadForAsync("friends"); Rebuild();
        }
        catch (Exception ex) { Toast(ex.Message, "error"); }
    }

    // ------------------------------------------------------------------ news

    private void PaneNews()
    {
        var x = _cx; var w = _cw;
        Header(T("settings.newsTitle"), T("settings.newsSub"), "globe");
        var c = Card(x, _y, w, 150);
        CL(c, T("settings.newsToggle"), 20, 18, w - 100, 24, 10.5f, true);
        CL(c, T("settings.newsToggleSub"), 20, 44, w - 100, 22, 8.8f, false, Muted);
        var tg = CT(c, w - 62, 20, App.Store.Settings.NewsEmail);
        tg.CheckedChanged += (_, _) => { App.SetSetting(s => s.NewsEmail = tg.Checked, serverKey: "NewsEmail"); Toast(T("settings.autoLoginSaved"), "success"); };
        CL(c, T("settings.newsNote"), 20, 86, w - 40, 22, 8.8f, false, Muted);
        _y += 162;
    }

    // ------------------------------------------------------------------ score

    private void PaneScore()
    {
        var x = _cx; var w = _cw;
        Header(T("settings.scoreTitle"), T("settings.scoreSub"), "lock");
        if (App.User == null)
        {
            var c0 = Card(x, _y, w, 132);
            CL(c0, T("settings.scoreLogin"), 20, 30, w - 40, 26, 12f, true);
            CL(c0, T("settings.scoreLoginSub"), 20, 60, w - 40, 22, 9.3f, false, Muted);
            var lb = CB(c0, T("settings.loginNow"), UiKind.Primary, 20, 88, 120, 34, "user");
            lb.Click += (_, _) => Host.ShowLogin();
            _y += 144; return;
        }
        if (_scoreLoading || !_scoreLoaded) { var cl = Card(x, _y, w, 70); CL(cl, T("common.loading"), 20, 24, 200, 24, 10f, false, Muted); _y += 82; return; }
        if (_score is not { } s || s.ValueKind != JsonValueKind.Object)
        {
            var ce = Card(x, _y, w, 90);
            CL(ce, T("settings.scoreLoadFailed") + (_scoreError.Length > 0 ? "：" + _scoreError : ""), 20, 30, w - 40, 26, 9.5f, false, DangerC);
            _y += 102; return;
        }
        var score = s.Int("score"); var cap = s.Int("cap"); var baseCap = s.Int("baseCap", 150); var rec = s.Int("recoveryPerDay", 1);
        var c = Card(x, _y, w, 236);
        CL(c, T("settings.scoreValue"), 20, 16, 200, 22, 9.5f, false, Muted);
        CL(c, score.ToString(), 20, 40, 200, 64, 40f, true, Accent);
        CL(c, "/ " + cap, 130, 74, 80, 28, 13f, false, Muted);
        var np = s.Get("nextPenalty");
        if (np is { } npv && npv.ValueKind == JsonValueKind.Object)
            CL(c, T("settings.scoreNextPenalty", ("level", npv.Str("level")), ("min", npv.Int("min").ToString()), ("max", npv.Int("max").ToString())), 20, 114, w - 40, 24, 10f, true);
        CL(c, T("settings.scoreBaseCap", ("value", baseCap.ToString())) + "   ·   " + T("settings.scoreRecovery", ("value", rec.ToString())) + "   ·   " + T("settings.scorePrivate"), 20, 142, w - 40, 22, 9f, false, Muted);
        var bar = new ScoreBar { Value = Math.Clamp((double)score / Math.Max(1, baseCap), 0, 1), Location = new Point(20, 172), Size = new Size(w - 40, 10), BackColor = CardC };
        c.Controls.Add(bar);
        CL(c, T("settings.scoreNote"), 20, 196, w - 40, 22, 8.6f, false, Muted);
        _y += 248;

        // 规则
        var rules = s.Get("rules");
        if (rules is { } rv && rv.ValueKind == JsonValueKind.Object)
        {
            var levels = AsList(rv.Get("levels") ?? default); var penalties = AsList(rv.Get("penalties") ?? default);
            var ch = 110 + (levels.Count + penalties.Count) * 30;
            var cr = Card(x, _y, w, ch);
            CL(cr, T("settings.scoreRulesLevels"), 20, 14, 200, 24, 11f, true);
            var ry = 46;
            foreach (var l in levels) { CL(cr, l.Int("min") + " – " + l.Int("max") + "  →  " + l.Str("penalty"), 20, ry, 300, 24, 9.5f, false); ry += 30; }
            CL(cr, T("settings.scoreRulesPenalties"), 20, ry + 8, 200, 24, 11f, true);
            ry += 40;
            foreach (var p in penalties) { CL(cr, p.Str("level") + "：" + p.Int("min") + " – " + p.Int("max"), 20, ry, 300, 24, 9.5f, false); ry += 30; }
            _y += ch + 12;
        }
        var note = AsList(s.Get("notes") ?? default);
        if (note.Count > 0)
        {
            var nh = 50 + note.Count * 28;
            var cn = Card(x, _y, w, nh);
            CL(cn, T("settings.scoreRulesNotes"), 20, 14, 200, 24, 11f, true);
            var ny = 46;
            foreach (var n in note) { var txt = n.ValueKind == JsonValueKind.String ? n.GetString() ?? "" : n.ToString(); CL(cn, "· " + txt, 20, ny, w - 40, 24, 8.8f, false, Muted); ny += 28; }
            _y += nh + 12;
        }
    }

    // ------------------------------------------------------------------ theme

    private void PaneTheme()
    {
        var x = _cx; var w = _cw;
        Header(T("settings.themeTitle"), T("settings.themeSub"), "shirt");
        var support = App.Support;
        var s = App.Store.Settings;
        var cardW = (w - 12) / 2;
        var c1 = Card(x, _y, w, 112);
        CL(c1, T("settings.themeSupportOnly"), 20, 14, w - 40, 22, 10f, true);
        CL(c1, support ? T("settings.themeSupportHint") : T("settings.themeSupportHintGuest"), 20, 40, w - 40, 22, 8.8f, false, Muted);
        CL(c1, T("settings.themeLockedHint"), 20, 66, w - 40, 20, 8.4f, false, Muted);
        _y += 124;

        // 主题色网格 4 列
        var tw = (w - 36) / 4;
        var th = 104;
        var idx = 0;
        foreach (var t in ThemeManager.Themes)
        {
            var col = idx % 4; var row = idx / 4;
            var active = string.Equals(s.ThemeColor, t.Id, StringComparison.OrdinalIgnoreCase);
            var locked = !t.Free && !support;
            var card = new ThemeCard(t, active, locked) { Location = new Point(x + col * (tw + 12), _y + row * (th + 12)), Size = new Size(tw, th), BackColor = CardC };
            var tid = t.Id;
            card.Click += (_, _) =>
            {
                if (!t.Free && !support) { Toast(T("settings.supportOnly"), "error"); return; }
                App.SetSetting(st => st.ThemeColor = tid, serverKey: "ThemeColor");
                App.ApplyTheme();
                Host.RefreshChrome();
                Toast(T("settings.themeApplied"), "success");
                _ = App.ReportGrowthEventAsync("theme");
                Rebuild();
            };
            Controls.Add(card);
            idx++;
        }
        _y += ((idx + 3) / 4) * (th + 12) + 4;

        // 背景预设
        var c2 = Card(x, _y, w, 56 + 96 + 14);
        CL(c2, T("settings.backgroundTitle"), 20, 14, 200, 24, 11f, true);
        CL(c2, T("settings.backgroundSub"), 20, 38, w - 40, 20, 8.6f, false, Muted);
        var bw = (w - 52) / 6;
        for (var i = 0; i < ThemeManager.Backgrounds.Length; i++)
        {
            var b = ThemeManager.Backgrounds[i];
            var active = string.Equals(s.BackgroundId, b.Id, StringComparison.OrdinalIgnoreCase);
            var bc = new BgCard(b.Id, b.NameKey, active) { Location = new Point(20 + i * (bw + 8), 66), Size = new Size(bw, 82), BackColor = CardC };
            var bid = b.Id;
            bc.Click += (_, _) =>
            {
                App.SetSetting(st => st.BackgroundId = bid, serverKey: "BackgroundId");
                App.ApplyTheme();
                Host.RefreshChrome();
                Rebuild();
            };
            c2.Controls.Add(bc);
        }
        _y += 56 + 96 + 26;

        // 兑换 Support
        var c3 = Card(x, _y, w, 100);
        CL(c3, T("settings.redeemTitle"), 20, 14, 240, 24, 11f, true);
        CL(c3, T("settings.redeemSub"), 20, 40, w - 40, 20, 8.6f, false, Muted);
        var ri = CI(c3, T("settings.redeemPlaceholder"), 20, 68, 260, 36);
        var rb = CB(c3, T("settings.redeemSubmit"), UiKind.Primary, 292, 68, 96, 36, "check");
        rb.Click += async (_, _) =>
        {
            var code = ri.Value.Trim();
            if (code.Length == 0) { Toast(T("settings.redeemEmpty"), "error"); return; }
            try
            {
                rb.Enabled = false;
                await App.Api.SendAsync(HttpMethod.Post, "api/support/redeem", new { code });
                Toast(T("settings.redeemSuccess"), "success");
                try { var me = await App.Api.SendAsync(HttpMethod.Get, "api/me"); App.ApplyUser(AuthUser.From(me)); } catch { }
                Rebuild();
            }
            catch (Exception ex) { Toast(T("settings.redeemFailed") + "：" + ex.Message, "error"); }
            finally { rb.Enabled = true; }
        };
        _y += 112;
    }

    // ------------------------------------------------------------------ language / isolation / download

    private void PaneLanguage()
    {
        var x = _cx; var w = _cw;
        Header(T("settings.langTitle"), T("settings.langSub"), "globe");
        var names = new (string Code, string Name)[] { ("zh-CN", "简体中文"), ("en-GB", "English (UK)"), ("en-US", "English (US)"), ("ru", "Русский"), ("fr", "Français") };
        var cw = (w - 28) / 4;
        var c = Card(x, _y, w, 46 + ((names.Length + 3) / 4) * 74 + 10);
        var idx = 0;
        foreach (var (code, name) in names)
        {
            var col = idx % 4; var row = idx / 4;
            var active = I18n.Lang == code;
            var cb = Btn(name, active ? UiKind.Primary : UiKind.Secondary, 44);
            cb.Location = new Point(20 + col * (cw + 8), 18 + row * 74);
            cb.Width = cw;
            var cc = code;
            cb.Click += (_, _) =>
            {
                if (I18n.Lang == cc) return;
                I18n.Load(cc);
                App.SetSetting(s => s.Language = cc, serverKey: "Language");
                Host.RefreshChrome();
                Toast(T("settings.langChanged"), "success");
                Rebuild();
            };
            c.Controls.Add(cb);
            idx++;
        }
        CL(c, T("settings.langHint"), 20, c.Height - 34, w - 40, 22, 8.6f, false, Muted);
        _y += c.Height + 12;
    }

    private void PaneIsolation()
    {
        var x = _cx; var w = _cw;
        Header(T("settings.isoTitle"), T("settings.isoSub"), "folder");
        var cur = App.Store.Settings.VersionIsolation == "shared" ? "shared" : "isolated";
        var cw = (w - 52) / 2;
        var opts = new (string Id, string Title, string Desc)[] { ("isolated", T("settings.isoIsolated"), T("settings.isoIsolatedDesc")), ("shared", T("settings.isoShared"), T("settings.isoSharedDesc")) };
        for (var i = 0; i < opts.Length; i++)
        {
            var o = opts[i];
            var active = cur == o.Id;
            var card = new OptionCard(o.Title, o.Desc, active) { Location = new Point(x + i * (cw + 12), _y), Size = new Size(cw, 92), BackColor = CardC };
            var oid = o.Id;
            card.Click += (_, _) =>
            {
                App.SetSetting(s => s.VersionIsolation = oid, serverKey: "VersionIsolation");
                _ = BridgeReq("set-config", new { isolation = oid }, 8000).ContinueWith(_ => { });
                Toast(T("settings.isoSaved"), "success");
                Rebuild();
            };
            Controls.Add(card);
        }
        _y += 104;
        var c = Card(x, _y, w, 50);
        CL(c, T("settings.isoHint"), 20, 14, w - 40, 24, 8.8f, false, Muted);
        _y += 62;
    }

    private void PaneDownload()
    {
        var x = _cx; var w = _cw;
        Header(T("settings.dlTitle"), T("settings.dlSub"), "download");
        var c = Card(x, _y, w, 196);
        CL(c, T("settings.dlUnlimited"), 20, 18, w - 100, 24, 10.5f, true);
        CL(c, T("settings.dlUnlimitedSub"), 20, 44, w - 100, 20, 8.6f, false, Muted);
        var unlimited = App.Store.Settings.DownloadSpeedLimitKb <= 0;
        var tg = CT(c, w - 62, 20, unlimited);
        CL(c, T("settings.dlLimit"), 20, 84, 200, 22, 9.3f, false, Muted);
        CL(c, T("settings.dlUnit"), w - 190, 84, 120, 22, 9.3f, false, Muted);
        var inp = CI(c, T("settings.dlLimitPh"), 20, 108, 300, 38, App.Store.Settings.DownloadSpeedLimitKb > 0 ? App.Store.Settings.DownloadSpeedLimitKb.ToString() : "");
        inp.ReadOnly = unlimited;
        var unit = CB(c, T("settings.dlUnitKb"), UiKind.Secondary, w - 190, 108, 150, 38);
        CL(c, T("settings.dlHint"), 20, 160, w - 40, 22, 8.6f, false, Muted);
        tg.CheckedChanged += (_, _) =>
        {
            unlimited = tg.Checked;
            inp.ReadOnly = unlimited;
            if (unlimited) { App.SetSetting(s => s.DownloadSpeedLimitKb = 0, serverKey: "DownloadSpeedLimitKb"); SaveSpeed(0); }
        };
        var sv = CB(c, T("common.save"), UiKind.Primary, w - 110, 108, 86, 38, "save");
        sv.Click += (_, _) =>
        {
            if (unlimited) { SaveSpeed(0); Toast(T("settings.dlSaved"), "success"); return; }
            if (!int.TryParse(inp.Value.Trim(), out var kb) || kb <= 0 || kb > 1000000) { Toast(T("settings.dlInvalid"), "error"); return; }
            App.SetSetting(s => s.DownloadSpeedLimitKb = kb, serverKey: "DownloadSpeedLimitKb");
            SaveSpeed(kb);
            Toast(T("settings.dlSaved"), "success");
        };
        _y += 208;

        // v9：下载界面物理动效档位（Off / Low 10FPS / High 30FPS / Max 60FPS）
        var mc = Card(x, _y, w, 152);
        CL(mc, "下载界面动效", 20, 16, w - 40, 24, 10.5f, true);
        CL(mc, "控制下载悬浮小窗与下载页的物理动效帧率：关闭（默认）最省 CPU，档位越高越流畅。", 20, 42, w - 40, 20, 8.6f, false, Muted);
        var opts = new (string Id, string Label)[] { ("off", "关闭（默认）"), ("low", "低 · 10 FPS"), ("high", "高 · 30 FPS"), ("max", "最高 · 60 FPS") };
        var ow = (w - 40 - 3 * 10) / 4;
        for (var i = 0; i < opts.Length; i++)
        {
            var oid = opts[i].Id;
            var active = string.Equals(App.Store.Settings.DownloadMotion, oid, StringComparison.OrdinalIgnoreCase);
            var ob = CB(mc, opts[i].Label, active ? UiKind.Primary : UiKind.Secondary, 20 + i * (ow + 10), 78, ow, 36);
            ob.Click += (_, _) => { App.SetSetting(st => st.DownloadMotion = oid, serverKey: "DownloadMotion"); Rebuild(); };
        }
        CL(mc, "下载悬浮小窗：悬停显示 进度 · 速度；左键展开查看各任务进度（如 Fabric 12.4/16.2 · 80%），右键拖动位置；展开/收起带物理动效。", 20, 124, w - 40, 20, 8.4f, false, Muted);
        _y += 152 + 12;
    }

    private void SaveSpeed(int kb)
    {
        App.SetSetting(s => s.DownloadSpeedLimitKb = kb, serverKey: "DownloadSpeedLimitKb");
        _ = BridgeReq("set-config", new { downloadSpeedLimitKb = kb }, 8000).ContinueWith(_ => { });
    }

    // ------------------------------------------------------------------ memory

    private void PaneMemory()
    {
        var x = _cx; var w = _cw;
        Header(T("settings.memTitle"), T("settings.memSub"), "zoom");
        var total = _memTotalMb; var launcher = _memLauncherMb; var game = _memGameMb;
        var c1 = Card(x, _y, w, 190);
        CL(c1, T("settings.memSystem"), 20, 16, 200, 22, 9.3f, false, Muted);
        CL(c1, total > 0 ? total.ToString("0") + " MB  (" + (total / 1024).ToString("0.0") + " GB)" : T("settings.memNoStatus"), 20, 38, w - 40, 24, 11f, true);
        var b1 = new MemBar { Value = 1, Location = new Point(20, 68), Size = new Size(w - 40, 8), BackColor = CardC };
        c1.Controls.Add(b1);
        CL(c1, T("settings.memLauncher"), 20, 88, 200, 22, 9.3f, false, Muted);
        CL(c1, launcher.ToString("0.0") + " MB", w - 200, 88, 180, 22, 10f, true);
        var b2 = new MemBar { Value = total > 0 ? (float)Math.Clamp(launcher / total, 0, 1) : 0, Location = new Point(20, 118), Size = new Size(w - 40, 8), BackColor = CardC };
        c1.Controls.Add(b2);
        CL(c1, T("settings.memGame"), 20, 134, 200, 22, 9.3f, false, Muted);
        CL(c1, game.ToString("0.0") + " MB", w - 200, 134, 180, 22, 10f, true);
        var b3 = new MemBar { Value = total > 0 ? (float)Math.Clamp(game / total, 0, 1) : 0, Location = new Point(20, 162), Size = new Size(w - 40, 8), BackColor = CardC };
        c1.Controls.Add(b3);
        _y += 202;

        // 游戏内存设置
        var c2 = Card(x, _y, w, 166);
        CL(c2, T("settings.memGameSet"), 20, 16, w - 40, 24, 11.5f, true);
        CL(c2, T("settings.memGameSetSub"), 20, 42, w - 40, 22, 8.8f, false, Muted);
        var gb = App.Store.Settings.MemoryGb <= 0 ? 4 : App.Store.Settings.MemoryGb;
        var mi = CI(c2, "4", 20, 82, 130, 38, gb.ToString("0.##"));
        CL(c2, "GB  (" + T("settings.memGameSetSub") + ")", 162, 90, 320, 22, 8.8f, false, Muted);
        var sb = CB(c2, T("common.save"), UiKind.Primary, w - 110, 82, 86, 38, "save");
        sb.Click += (_, _) =>
        {
            if (!double.TryParse(mi.Value.Trim(), out var v) || v < 0.1 || v > 100) { Toast(T("settings.memBoom"), "error"); return; }
            var mb = (int)Math.Round(v * 1024);
            App.SetSetting(s => s.MemoryGb = v, serverKey: "MemoryGb");
            App.Config.MemoryMb = mb;
            try { App.Config.Save(); } catch { }
            _ = BridgeReq("set-config", new { memoryMb = mb }, 8000).ContinueWith(_ => { });
            Toast(T("settings.memSaved", ("gb", v.ToString("0.##"))), "success");
        };
        CL(c2, T("settings.memNote"), 20, 132, w - 40, 22, 8.6f, false, Muted);
        _y += 178;
    }

    // ------------------------------------------------------------------ terms

    private void PaneTerms()
    {
        var x = _cx; var w = _cw;
        Header(T("settings.termsTitle"), T("settings.termsSub"), "flag");

        // 开关
        var c0 = Card(x, _y, w, 132);
        CL(c0, T("terms.showToggle"), 20, 18, w - 100, 24, 10.5f, true);
        CL(c0, T("terms.showSub"), 20, 44, w - 100, 20, 8.6f, false, Muted);
        var tg = CT(c0, w - 62, 20, App.Store.Settings.ShowTerms);
        tg.CheckedChanged += (_, _) => { App.SetSetting(s => s.ShowTerms = tg.Checked, serverKey: "ShowTerms"); Toast(T("settings.autoLoginSaved"), "success"); };
        CL(c0, T("terms.religionToggle"), 20, 74, w - 100, 24, 10.5f, true);
        CL(c0, T("terms.religionSub"), 20, 100, w - 100, 20, 8.6f, false, Muted);
        var rt = CT(c0, w - 62, 76, App.Store.Settings.ShowReligionTerms);
        rt.CheckedChanged += (_, _) => { App.SetSetting(s => s.ShowReligionTerms = rt.Checked, serverKey: "ShowReligionTerms"); Toast(T("settings.autoLoginSaved"), "success"); };
        _y += 144;

        // 投稿
        var c1 = Card(x, _y, w, 140);
        CL(c1, T("settings.termsSubmitTitle"), 20, 14, w - 40, 24, 11.5f, true);
        CL(c1, T("settings.termsSubmitSub"), 20, 40, w - 40, 22, 8.8f, false, Muted);
        var ti = CI(c1, T("settings.termsPlaceholder"), 20, 76, 320, 36);
        var tb = CB(c1, T("settings.termsSubmit"), UiKind.Primary, 352, 76, 96, 36, "upload");
        tb.Click += async (_, _) =>
        {
            var txt = ti.Value.Trim();
            if (txt.Length == 0) { Toast(T("settings.termsEmpty"), "error"); return; }
            if (txt.Length > 20) { Toast(T("settings.termsTooLong"), "error"); return; }
            if (App.User == null) { Host.ShowLogin(); return; }
            try
            {
                tb.Enabled = false;
                await App.Api.SendAsync(HttpMethod.Post, "api/terms/submissions", new { text = txt, category = "daily" });
                Toast(T("settings.termsSubmitted"), "success");
                ti.Value = "";
            }
            catch (Exception ex) { Toast(ex.Message, "error"); }
            finally { tb.Enabled = true; }
        };
        CL(c1, T("settings.termsRules"), 20, 116, w - 40, 18, 8.4f, false, Muted);
        _y += 152;

        if (App.IsAdmin)
        {
            var adminList = _adminTerms.Count > 0 ? _adminTerms : _publicTerms;
            var editH = _draft is null ? 0 : 150;
            var ah = 112 + Math.Max(1, adminList.Count) * 44 + editH;
            var ca = Card(x, _y, w, ah);
            CL(ca, T("terms.adminTitle"), 20, 14, w - 300, 24, 11.5f, true);
            CL(ca, T("terms.adminSub"), 20, 40, w - 300, 20, 8.6f, false, Muted);
            var add = CB(ca, T("terms.add"), UiKind.Primary, w - 150, 14, 110, 34, "add");
            add.Click += (_, _) => { _draft = new TermDraft(); Rebuild(); };
            if (_draft is not null) BuildTermEditor(ca, _draft, 72);
            var ry = 76 + editH;
            if (adminList.Count == 0) CL(ca, T("terms.adminEmpty"), 20, ry, w - 40, 22, 9f, false, Muted);
            foreach (var t in adminList)
            {
                var tid = t.Str("id"); var txt = t.Str("text"); var tag = t.Str("tag"); var active = t.Bool("active", true); var cat = t.Str("category"); var fest = t.Str("festivalName");
                CL(ca, txt, 20, ry, 360, 24, 10f, true, active ? TextC : Muted);
                var chip = Ui.Chip((cat == "festival" ? T("terms.catFestival") + (fest.Length > 0 ? "·" + fest : "") : T("terms.catDaily")) + (tag == "religion" ? " · " + T("terms.tagReligion") : "") + (active ? "" : " · " + T("terms.hidden")));
                chip.Location = new Point(390, ry + 2); chip.BackColor = CardC; chip.ForeColor = tag == "religion" ? Accent : Muted; ca.Controls.Add(chip);
                var eb = CB(ca, T("terms.edit"), UiKind.Secondary, w - 220, ry - 4, 66, 30, "edit");
                eb.Click += (_, _) => { _draft = new TermDraft { Id = tid, Text = txt, Category = cat, FestivalName = fest, Tag = tag, Weight = t.Int("weight", 1), Active = active }; Rebuild(); };
                var db = CB(ca, T("terms.remove"), UiKind.Ghost, w - 146, ry - 4, 66, 30, "delete");
                db.Click += async (_, _) =>
                {
                    if (!Host.Confirm(T("terms.remove"), T("terms.confirmDelete", ("text", txt)), T("terms.remove"), true)) return;
                    try { await App.Api.SendAsync(HttpMethod.Delete, "api/admin/terms/" + tid); Toast(T("terms.adminDeleted"), "success"); _termsLoaded = false; await LoadForAsync("terms"); Rebuild(); } catch (Exception ex) { Toast(ex.Message, "error"); }
                };
                ry += 44;
            }
            if (editH > 0) { /* height estimate */ }
            _y += ah + 12;
        }
        else
        {
            var cl = Card(x, _y, w, 60);
            CL(cl, T("terms.loginAdminHint"), 20, 18, w - 40, 24, 8.8f, false, Muted);
            _y += 72;
        }

        // 公共标语列表
        var lh = 64 + Math.Max(1, _publicTerms.Count) * 32;
        var cp = Card(x, _y, w, lh);
        CL(cp, T("terms.listTitle"), 20, 14, 200, 24, 11f, true);
        if (_termsLoading) CL(cp, T("common.loading"), 20, 54, 200, 22, 9f, false, Muted);
        else if (_publicTerms.Count == 0) CL(cp, T("terms.adminEmpty"), 20, 54, 200, 22, 9f, false, Muted);
        var py = 48;
        foreach (var t in _publicTerms)
        {
            var tag = t.Str("tag");
            var txt = t.Str("text");
            if (tag == "religion" && !App.Store.Settings.ShowReligionTerms) continue;
            CL(cp, "· " + txt, 20, py, w - 40, 24, 9.3f, false);
            if (tag == "religion") { var cc = Ui.Chip(T("terms.tagReligion")); cc.Location = new Point(w - 120, py + 1); cc.BackColor = CardC; cc.ForeColor = Accent; cp.Controls.Add(cc); }
            py += 32;
        }
        _y += lh + 12;
    }

    private void BuildTermEditor(UiCard ca, TermDraft d, int y)
    {
        var ti = CI(ca, T("terms.textLabel"), 20, y, 300, 36, d.Text);
        var fest = CI(ca, T("terms.festivalName"), 336, y, 140, 36, d.FestivalName);
        var weight = CI(ca, T("terms.weight"), 492, y, 80, 36, d.Weight.ToString());
        var active = CT(ca, 592, y + 6, d.Active);
        CL(ca, T("terms.active"), 640, y + 8, 60, 22, 8.8f, false, Muted);
        var catBtn = CB(ca, d.Category == "festival" ? T("terms.catFestival") : T("terms.catDaily"), UiKind.Secondary, 20, y + 46, 96, 32);
        catBtn.Click += (_, _) => { d.Category = d.Category == "festival" ? "daily" : "festival"; d.Text = ti.Value; d.FestivalName = fest.Value; Rebuild(); };
        var tagBtn = CB(ca, d.Tag == "religion" ? T("terms.tagReligion") : T("terms.tagNormal"), UiKind.Secondary, 128, y + 46, 120, 32);
        tagBtn.Click += (_, _) => { d.Tag = d.Tag == "religion" ? "" : "religion"; d.Text = ti.Value; d.FestivalName = fest.Value; Rebuild(); };
        var save = CB(ca, T("terms.save"), UiKind.Primary, 260, y + 46, 86, 32, "save");
        var cancel = CB(ca, T("common.cancel"), UiKind.Ghost, 358, y + 46, 72, 32);
        cancel.Click += (_, _) => { _draft = null; Rebuild(); };
        save.Click += async (_, _) =>
        {
            var text = ti.Value.Trim();
            var body = new { text, category = d.Category, festivalName = (d.Category == "festival" ? fest.Value.Trim() : ""), tag = d.Tag, weight = int.TryParse(weight.Value.Trim(), out var ww) ? ww : 1, active = active.Checked };
            try
            {
                if (d.Id.Length == 0) await App.Api.SendAsync(HttpMethod.Post, "api/admin/terms", body);
                else await App.Api.SendAsync(HttpMethod.Put, "api/admin/terms/" + d.Id, body);
                Toast(T("terms.adminSaved"), "success");
                _draft = null; _termsLoaded = false; await LoadForAsync("terms"); Rebuild();
            }
            catch (Exception ex) { Toast(ex.Message, "error"); }
        };
    }

    // ------------------------------------------------------------------ about

    private void PaneAbout()
    {
        var x = _cx; var w = _cw;
        Header(T("settings.aboutTitle"), T("settings.aboutSub"), "info");
        var c = Card(x, _y, w, 250);
            CL(c, "MChub  " + MainForm.AppVersion + "  ·  MD3 团队", 20, 18, w - 40, 28, 13f, true);
        CL(c, T("about.tagline"), 20, 52, w - 40, 24, 9.5f, false, Muted);
        CL(c, T("about.thanksPcl"), 20, 86, w - 40, 22, 8.8f, false);
        CL(c, T("about.thanksAi"), 20, 112, w - 40, 22, 8.8f, false);
            CL(c, T("about.foot", ("version", MainForm.AppVersion)), 20, 148, w - 40, 22, 8.6f, false, Muted);
        var ob = CB(c, T("settings.aboutOpen"), UiKind.Primary, 20, 186, 140, 36, "info");
        ob.Click += (_, _) => Host.Navigate("about");
        _y += 262;
    }

    // ------------------------------------------------------------------ custom child controls

    private sealed class SettingsRow : Control
    {
        public string Key; public string Glyph; public string Text; public bool Active; private bool _hover;
        public event Action<string>? Clicked;
        public SettingsRow(string key, string glyph, string text, bool active)
        {
            Key = key; Glyph = glyph; Text = text; Active = active;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Cursor = Cursors.Hand;
        }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e) { Clicked?.Invoke(Key); base.OnClick(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = ThemeManager.Pal;
            var r = new RectangleF(0, 0, Width - 1, Height - 1);
            if (Active) Ui.FillRound(g, r, p.AccentSoft, 9);
            else if (_hover) Ui.FillRound(g, r, ThemeManager.Alpha(p.CardAlt, 150), 9);
            using (var f = Ui.IconF(10f)) Ui.Text(g, Ui.Glyph(Glyph), f, Active ? p.Accent : p.Muted, new RectangleF(14, 0, 22, Height), StringAlignment.Center, StringAlignment.Center);
            using (var f = Ui.F(9.5f, Active)) Ui.Text(g, Text, f, Active ? p.Accent : p.Text, new RectangleF(40, 0, Width - 62, Height), StringAlignment.Near, StringAlignment.Center);
            using (var f = Ui.IconF(7f)) Ui.Text(g, Ui.Glyph("right"), f, p.Faint, new RectangleF(Width - 26, 0, 16, Height), StringAlignment.Center, StringAlignment.Center);
        }
    }

    private sealed class IconBox : Control
    {
        private readonly string _glyph;
        public IconBox(string glyph, int size = 26) { _glyph = glyph; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            using var f = Ui.IconF(11.5f);
            Ui.Text(g, Ui.Glyph(_glyph), f, ThemeManager.Pal.Accent, ClientRectangle, StringAlignment.Center, StringAlignment.Center);
        }
    }

    private sealed class PlatformAvatar : Control
    {
        public AuthUser? User;
        public PlatformAvatar() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true); BackColor = ThemeManager.Pal.Card; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            AvatarPainter.DrawPlatform(g, new Rectangle(0, 0, Width, Height), User, (int)(Math.Min(Width, Height) / 2));
        }
    }

    private sealed class OfflineAvatarPreview : Control
    {
        public string Name = "";
        public OfflineAvatarPreview() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true); BackColor = ThemeManager.Pal.Card; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, Width, Height);
            AvatarPainter.DrawOffline(g, r, string.IsNullOrWhiteSpace(Name) ? "Steve" : Name);
        }
    }

    private sealed class ThemeCard : Control
    {
        private readonly ThemeInfo _info; private readonly bool _active; private readonly bool _locked; private bool _hover;
        public ThemeCard(ThemeInfo info, bool active, bool locked)
        {
            _info = info; _active = active; _locked = locked;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = ThemeManager.Pal;
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            Ui.FillRound(g, r, p.Card, 12);
            Ui.StrokeRound(g, r, _active ? p.Accent : (_hover ? p.Faint : p.Border), 12, _active ? 1.8f : 1f);
            var sr = new RectangleF(8, 8, Width - 16, 46);
            Ui.FillRoundGrad(g, sr, ColorTranslator.FromHtml(_info.A), ColorTranslator.FromHtml(_info.B), 8);
            if (_active)
            {
                using var wb = new SolidBrush(Color.White);
                g.FillEllipse(wb, Width - 30, 14, 16, 16);
                using var wf = Ui.IconF(7f);
                Ui.Text(g, Ui.Glyph("check"), wf, p.Accent, new RectangleF(Width - 30, 14, 16, 16), StringAlignment.Center, StringAlignment.Center);
            }
            if (_locked)
            {
                using var lb = new SolidBrush(Color.FromArgb(160, 255, 255, 255));
                g.FillEllipse(lb, Width - 30, 14, 16, 16);
                using var lf = Ui.IconF(7f);
                Ui.Text(g, Ui.Glyph("lock"), lf, p.Muted, new RectangleF(Width - 30, 14, 16, 16), StringAlignment.Center, StringAlignment.Center);
            }
            using (var f = Ui.F(8.8f, true)) Ui.Text(g, I18n.T(_info.NameKey), f, p.Text, new RectangleF(10, 58, Width - 20, 20), StringAlignment.Near, StringAlignment.Center, false, true);
            using (var f2 = Ui.F(7.6f)) Ui.Text(g, _info.A + " · " + _info.B, f2, p.Muted, new RectangleF(10, 79, Width - 20, 16), StringAlignment.Near, StringAlignment.Center, false, true);
        }
    }

    private sealed class BgCard : Control
    {
        private readonly string _id; private readonly string _nameKey; private readonly bool _active;
        public BgCard(string id, string nameKey, bool active)
        {
            _id = id; _nameKey = nameKey; _active = active;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = ThemeManager.Pal;
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            Ui.FillRound(g, r, p.Card, 12);
            Ui.StrokeRound(g, r, _active ? p.Accent : p.Border, 12, _active ? 1.8f : 1f);
            var sr = new RectangleF(6, 6, Width - 12, 46);
            var (from, to) = ThemeManager.BackgroundColors(_id, p);
            Ui.FillRoundGrad(g, sr, from, to, 8);
            using var f = Ui.F(8.4f, true);
            Ui.Text(g, I18n.T(_nameKey), f, p.Text, new RectangleF(6, 56, Width - 12, 20), StringAlignment.Center, StringAlignment.Center);
        }
    }

    private sealed class OptionCard : Control
    {
        private readonly string _title; private readonly string _desc; private readonly bool _active;
        public OptionCard(string title, string desc, bool active)
        {
            _title = title; _desc = desc; _active = active;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = ThemeManager.Pal;
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            Ui.FillRound(g, r, _active ? p.AccentSoft : p.Card, 12);
            Ui.StrokeRound(g, r, _active ? p.Accent : p.Border, 12, _active ? 1.8f : 1f);
            using (var f = Ui.F(10.5f, true)) Ui.Text(g, _title, f, p.Text, new RectangleF(18, 16, Width - 30, 24), StringAlignment.Near, StringAlignment.Center);
            using (var f = Ui.F(8.8f)) Ui.Text(g, _desc, f, p.Muted, new RectangleF(18, 44, Width - 30, 20), StringAlignment.Near, StringAlignment.Center, false, true);
            using var gf = Ui.IconF(9f);
            Ui.Text(g, Ui.Glyph(_active ? "check" : "right"), gf, _active ? p.Accent : p.Faint, new RectangleF(Width - 32, 16, 20, 24), StringAlignment.Center, StringAlignment.Center);
        }
    }

    private sealed class ScoreBar : Control
    {
        public double Value;
        public ScoreBar() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = ThemeManager.Pal;
            Ui.FillRound(g, new RectangleF(0, 0, Width, Height), p.Border, Height / 2f);
            var w = (float)(Width * Math.Clamp(Value, 0, 1));
            if (w > 2) Ui.FillRoundGrad(g, new RectangleF(0, 0, w, Height), p.Accent, p.Accent2, Height / 2f);
        }
    }

    private sealed class MemBar : Control
    {
        public float Value;
        public MemBar() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            var p = ThemeManager.Pal;
            Ui.FillRound(g, new RectangleF(0, 0, Width, Height), p.Border, Height / 2f);
            var w = Width * Math.Clamp(Value, 0, 1);
            if (w > 2) Ui.FillRoundGrad(g, new RectangleF(0, 0, w, Height), p.Accent, p.Accent2, Height / 2f);
        }
    }
}
